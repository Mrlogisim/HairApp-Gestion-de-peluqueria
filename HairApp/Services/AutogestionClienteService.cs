using System.ComponentModel.DataAnnotations;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.Options;
using HairApp.Models.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HairApp.Services
{
    /// <summary>
    /// Orquesta las operaciones del Portal de Autogestión del Cliente garantizando titularidad estricta
    /// derivada del usuario autenticado y reutilizando las reglas de ClienteService, TurnoService,
    /// PromocionService y ResenaService.
    /// </summary>
    public class AutogestionClienteService
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<Usuario> _userManager;
        private readonly TurnoService _turnoService;
        private readonly ResenaService _resenaService;
        private readonly CuentaClienteAuditoriaService _cuentaAuditoria;
        private readonly AuditoriaService _auditoriaService;
        private readonly IEmailDeliveryService _emailDelivery;
        private readonly AutogestionClientesOptions _options;

        public AutogestionClienteService(
            ApplicationDbContext context,
            UserManager<Usuario> userManager,
            TurnoService turnoService,
            ResenaService resenaService,
            CuentaClienteAuditoriaService cuentaAuditoria,
            AuditoriaService auditoriaService,
            IEmailDeliveryService emailDelivery,
            IOptions<AutogestionClientesOptions> options)
        {
            _context = context;
            _userManager = userManager;
            _turnoService = turnoService;
            _resenaService = resenaService;
            _cuentaAuditoria = cuentaAuditoria;
            _auditoriaService = auditoriaService;
            _emailDelivery = emailDelivery;
            _options = options.Value ?? new AutogestionClientesOptions();
        }

        private static string NormalizarTexto(string? texto) =>
            string.IsNullOrWhiteSpace(texto) ? string.Empty : Regex.Replace(texto.Trim(), @"\s+", " ");

        private static string? ValidarFotoPerfilUrl(string? fotoPerfil, out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(fotoPerfil))
                return null;

            var limpia = fotoPerfil.Trim();
            if (limpia.Length > 512)
            {
                error = "La ruta o URL de la foto de perfil no puede superar los 512 caracteres.";
                return null;
            }

            if (limpia.Contains("..", StringComparison.Ordinal))
            {
                error = "La ruta de la foto de perfil no es válida.";
                return null;
            }

            if (!(limpia.StartsWith("/", StringComparison.Ordinal) ||
                  limpia.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                  limpia.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
            {
                error = "La foto de perfil debe ser una ruta interna válida o una URL http/https.";
                return null;
            }

            return limpia;
        }

        public async Task<ClienteContextoAutenticadoVm?> ObtenerContextoClienteAsync(int idUsuario)
        {
            if (idUsuario <= 0)
                return null;

            var cliente = await _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                    .ThenInclude(u => u!.Rol)
                .FirstOrDefaultAsync(c => c.IdUsuario == idUsuario);

            var u = cliente?.Usuario;
            if (cliente == null ||
                u == null ||
                !string.Equals(u.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase) ||
                !u.EmailConfirmed ||
                string.IsNullOrWhiteSpace(u.PasswordHash) ||
                !string.Equals(u.Rol?.Name, NombresRol.Cliente, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var tieneRolIdentity = await _context.UserRoles
                .AsNoTracking()
                .Join(_context.Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
                .AnyAsync(x => x.UserId == idUsuario && x.Name != null && x.Name.ToLower() == NombresRol.Cliente.ToLower());

            if (!tieneRolIdentity)
                return null;

            var nom = (u.Nombre ?? string.Empty).Trim();
            var ape = (u.Apellido ?? string.Empty).Trim();
            var ini = $"{(nom.Length > 0 ? nom[..1] : "")}{(ape.Length > 0 ? ape[..1] : "")}".ToUpperInvariant();

            return new ClienteContextoAutenticadoVm
            {
                IdUsuario = u.Id,
                IdCliente = cliente.Id,
                Nombre = nom,
                Apellido = ape,
                NombreCompleto = $"{nom} {ape}".Trim(),
                Email = u.Email ?? string.Empty,
                Dni = u.Dni,
                Telefono = u.Telefono,
                FechaNacimiento = cliente.FechaNacimiento,
                FotoPerfil = ValidarFotoPerfilUrl(u.FotoPerfil, out _),
                Iniciales = string.IsNullOrEmpty(ini) ? "CL" : ini
            };
        }

        private async Task<List<Turno>> CargarTurnosPropiosBaseAsync(int idCliente) =>
            await _context.Turnos
                .AsNoTracking()
                .Where(t => t.IdCliente == idCliente)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .Include(t => t.Ventas)
                .Include(t => t.Reseñas)
                .Include(t => t.ClientePromociones!)
                    .ThenInclude(cp => cp.Promocion)
                .OrderByDescending(t => t.Fecha)
                .ThenByDescending(t => t.Hora_Inicio)
                .ToListAsync();

        private async Task<AutogestionTurnoResumenVm> MapearTurnoResumenAsync(
            Turno t,
            DateTime ahoraLocal,
            HashSet<int> turnosElegiblesResena)
        {
            var detalles = t.Detalles ?? Enumerable.Empty<TurnoDetalles>();
            var servicios = detalles.Select(d => d.Servicio?.Nombre).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!).Distinct().ToList();
            var profesionales = detalles
                .Select(d => d.Peluquero?.Usuario != null ? $"{d.Peluquero.Usuario.Nombre} {d.Peluquero.Usuario.Apellido}".Trim() : null)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Select(n => n!)
                .Distinct()
                .ToList();

            var ventaActiva = (t.Ventas ?? Enumerable.Empty<VentaTurno>())
                .Where(v => v.Estado != EstadosVentaTurno.Anulada)
                .OrderByDescending(v => v.IdVentaTurno)
                .FirstOrDefault();

            var subtotalBase = detalles.Sum(d => d.Servicio?.Precio ?? 0m);
            var descuento = ventaActiva?.Descuento ?? 0m;
            var total = ventaActiva?.Total ?? subtotalBase;

            if (ventaActiva == null)
            {
                // Recuperar cotización auditada si se seleccionó una promoción en la reserva
                var cotAudit = await ObtenerCotizacionAuditadaTurnoAsync(t.Id_Turno);
                if (cotAudit.Descuento.HasValue && cotAudit.TotalEstimado.HasValue)
                {
                    descuento = cotAudit.Descuento.Value;
                    total = cotAudit.TotalEstimado.Value;
                }
            }

            var esFuturo = t.Fecha.ToDateTime(t.Hora_Inicio) > ahoraLocal;
            var esReservado = string.Equals(t.Estado, EstadosTurno.Reservado, StringComparison.OrdinalIgnoreCase);
            var yaResenado = (t.Reseñas?.Any() ?? false);

            return new AutogestionTurnoResumenVm
            {
                IdTurno = t.Id_Turno,
                Fecha = t.Fecha,
                HoraInicio = t.Hora_Inicio,
                HoraFin = t.Hora_Fin,
                Estado = t.Estado,
                SituacionTemporal = SituacionTemporalTurno.Calcular(t.Estado, t.Fecha, t.Hora_Inicio, t.Hora_Fin, ahoraLocal),
                Servicios = servicios,
                Profesionales = profesionales,
                ImporteTotal = total,
                Descuento = descuento,
                TieneVentaRegistrada = ventaActiva != null,
                EsCotizacionEstimada = ventaActiva == null,
                PuedeModificar = esReservado && esFuturo,
                PuedeCancelar = esReservado && esFuturo,
                YaTieneResena = yaResenado,
                PuedeResenar = !yaResenado && turnosElegiblesResena.Contains(t.Id_Turno),
                Observacion = t.Observacion
            };
        }

        private async Task<(string? PromocionNombre, decimal? Descuento, decimal? TotalEstimado, DateTime? FechaCreacionUtc)>
            ObtenerCotizacionAuditadaTurnoAsync(int idTurno)
        {
            var logs = await _context.Auditorias
                .AsNoTracking()
                .Where(a => a.Resultado == ResultadosAuditoria.Exito &&
                            a.EntidadAfectada == "Turno" &&
                            (a.TipoAccion == "Alta" || a.TipoAccion == "Modificacion" || a.TipoAccion == "AltaTurnoCliente" || a.TipoAccion == "ModificacionTurnoCliente") &&
                            a.Descripcion != null &&
                            a.Descripcion.Contains($"#{idTurno}"))
                .OrderByDescending(a => a.FechaHora)
                .ThenByDescending(a => a.IdAuditoria)
                .ToListAsync();

            var fechaCreacion = logs
                .Where(l => l.TipoAccion == "Alta" || l.TipoAccion == "AltaTurnoCliente")
                .OrderBy(l => l.FechaHora)
                .Select(l => (DateTime?)DateTime.SpecifyKind(l.FechaHora, DateTimeKind.Utc))
                .FirstOrDefault();

            foreach (var log in logs)
            {
                if (!string.IsNullOrWhiteSpace(log.Descripcion) && log.Descripcion.TrimStart().StartsWith('{'))
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(log.Descripcion);
                        var root = doc.RootElement;
                        if (root.TryGetProperty("idTurno", out var idProp) && idProp.GetInt32() == idTurno)
                        {
                            string? promoNom = root.TryGetProperty("nombrePromocion", out var pNom) && pNom.ValueKind == JsonValueKind.String
                                ? pNom.GetString()
                                : null;
                            decimal? desc = root.TryGetProperty("descuento", out var dEl) && dEl.TryGetDecimal(out var dVal) ? dVal : null;
                            decimal? tot = root.TryGetProperty("totalEstimado", out var tEl) && tEl.TryGetDecimal(out var tVal) ? tVal : null;
                            return (promoNom, desc, tot, fechaCreacion);
                        }
                    }
                    catch (JsonException)
                    {
                    }
                }
            }

            return (null, null, null, fechaCreacion);
        }

        public async Task<AutogestionDashboardVm?> ObtenerDashboardAsync(int idUsuario)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return null;

            var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var turnos = await CargarTurnosPropiosBaseAsync(ctx.IdCliente);
            var resenasInfo = await _resenaService.ObtenerMisResenasAsync(ctx.IdCliente);
            var elegiblesSet = resenasInfo.PendientesResena.Select(p => p.IdTurno).ToHashSet();

            var resumenes = new List<AutogestionTurnoResumenVm>(turnos.Count);
            foreach (var t in turnos)
            {
                resumenes.Add(await MapearTurnoResumenAsync(t, ahoraLocal, elegiblesSet));
            }

            var proximos = resumenes
                .Where(t => EstadosTurno.EsActivo(t.Estado) && t.Fecha.ToDateTime(t.HoraFin) >= ahoraLocal)
                .OrderBy(t => t.Fecha)
                .ThenBy(t => t.HoraInicio)
                .ToList();

            var ultimosRealizados = turnos
                .Where(t => EstadosTurno.EsFinalizado(t.Estado))
                .OrderByDescending(t => t.Fecha)
                .ThenByDescending(t => t.Hora_Inicio)
                .Take(5)
                .Select(t => MapearHistorialItem(t, elegiblesSet))
                .ToList();

            var promosVm = await ObtenerMisPromocionesPorClienteIdAsync(ctx.IdCliente);
            var promosDestacadas = promosVm.BeneficiosDisponibles
                .Concat(promosVm.PromocionesGenerales)
                .Take(4)
                .ToList();

            return new AutogestionDashboardVm
            {
                Cliente = ctx,
                ProximoTurno = proximos.FirstOrDefault(),
                ProximosTurnos = proximos.Take(5).ToList(),
                PromocionesDisponibles = promosDestacadas,
                UltimosServiciosRealizados = ultimosRealizados,
                TurnosPendientesResena = resenasInfo.PendientesResena.Take(5).ToList(),
                TotalTurnosActivos = resumenes.Count(t => EstadosTurno.EsActivo(t.Estado)),
                TotalTurnosConcluidos = turnos.Count(t => EstadosTurno.EsFinalizado(t.Estado))
            };
        }

        public async Task<AutogestionPerfilVm?> ObtenerPerfilAsync(int idUsuario)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return null;

            var (altaPresencial, altaWeb) = await _cuentaAuditoria.ObtenerAntiguedadClienteAsync(ctx.IdUsuario, ctx.IdCliente);
            var turnosEstados = await _context.Turnos
                .AsNoTracking()
                .Where(t => t.IdCliente == ctx.IdCliente)
                .Select(t => t.Estado)
                .ToListAsync();

            return new AutogestionPerfilVm
            {
                Cliente = ctx,
                FechaAltaPresencialUtc = altaPresencial,
                FechaAltaUsuarioWebUtc = altaWeb,
                CantidadTurnosTotales = turnosEstados.Count,
                CantidadTurnosConcluidos = turnosEstados.Count(EstadosTurno.EsFinalizado),
                Editar = new AutogestionEditarPerfilDto
                {
                    Nombre = ctx.Nombre,
                    Apellido = ctx.Apellido,
                    Telefono = ctx.Telefono ?? string.Empty,
                    FechaNacimiento = ctx.FechaNacimiento ?? new DateOnly(1995, 1, 1),
                    FotoPerfil = ctx.FotoPerfil
                }
            };
        }

        public async Task<ServiceResult> ActualizarPerfilAsync(int idUsuario, AutogestionEditarPerfilDto dto)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return ServiceResult.Fail("Sesión de cliente inválida.");

            if (dto == null)
                return ServiceResult.Fail("Los datos del perfil son obligatorios.");

            var nombre = NormalizarTexto(dto.Nombre);
            var apellido = NormalizarTexto(dto.Apellido);
            var telefono = NormalizarTexto(dto.Telefono);
            var hoyLocal = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            if (string.IsNullOrEmpty(nombre) || nombre.Length > 100)
                return ServiceResult.Fail("El nombre es obligatorio y no puede superar los 100 caracteres.", nameof(dto.Nombre));

            if (string.IsNullOrEmpty(apellido) || apellido.Length > 100)
                return ServiceResult.Fail("El apellido es obligatorio y no puede superar los 100 caracteres.", nameof(dto.Apellido));

            var digitosTel = ClienteService.SoloDigitos(telefono);
            if (string.IsNullOrEmpty(telefono) || telefono.Length > 30 || digitosTel.Length < 6)
                return ServiceResult.Fail("Ingresá un número de teléfono válido (al menos 6 dígitos).", nameof(dto.Telefono));

            if (dto.FechaNacimiento == default || dto.FechaNacimiento > hoyLocal || dto.FechaNacimiento < new DateOnly(1900, 1, 1))
                return ServiceResult.Fail("La fecha de nacimiento es obligatoria y no puede ser futura ni anterior a 1900.", nameof(dto.FechaNacimiento));

            var foto = ValidarFotoPerfilUrl(dto.FotoPerfil, out var errFoto);
            if (errFoto != null)
                return ServiceResult.Fail(errFoto, nameof(dto.FotoPerfil));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var cliente = await _context.Clientes
                    .Include(c => c.Usuario)
                    .FirstOrDefaultAsync(c => c.Id == ctx.IdCliente && c.IdUsuario == ctx.IdUsuario);

                if (cliente?.Usuario == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult.Fail("No se encontró tu perfil.");
                }

                cliente.Usuario.Nombre = nombre;
                cliente.Usuario.Apellido = apellido;
                cliente.Usuario.Telefono = telefono;
                cliente.Usuario.FotoPerfil = foto;
                cliente.FechaNacimiento = dto.FechaNacimiento;

                _cuentaAuditoria.AgregarEventoSinGuardar(
                    ctx.IdUsuario,
                    AccionesAuditoriaCuenta.ModificacionPerfilCliente,
                    new EventoCicloVidaCuentaPayload
                    {
                        IdUsuarioAfectado = ctx.IdUsuario,
                        IdClienteAfectado = ctx.IdCliente,
                        EstadoAnterior = cliente.Usuario.Estado,
                        EstadoNuevo = cliente.Usuario.Estado,
                        Motivo = "Actualización de datos personales del perfil desde autogestión",
                        Origen = "Autogestion"
                    });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("Tus datos personales se actualizaron correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudieron guardar los cambios del perfil.");
            }
        }

        public async Task<ServiceResult> SolicitarCambioCorreoAsync(
            int idUsuario,
            AutogestionSolicitarCambioCorreoDto dto,
            Func<int, string, string, string> buildConfirmUrl)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return ServiceResult.Fail("Sesión de cliente inválida.");

            var nuevoEmail = ClienteService.NormalizarEmail(dto.NuevoEmail);
            if (string.IsNullOrEmpty(nuevoEmail) || nuevoEmail.Length > 256 || !new EmailAddressAttribute().IsValid(nuevoEmail))
                return ServiceResult.Fail("Ingresá un correo electrónico nuevo válido.", nameof(dto.NuevoEmail));

            if (string.Equals(nuevoEmail, ClienteService.NormalizarEmail(ctx.Email), StringComparison.OrdinalIgnoreCase))
                return ServiceResult.Fail("El nuevo correo electrónico coincide con el actual.", nameof(dto.NuevoEmail));

            var usuario = await _userManager.FindByIdAsync(idUsuario.ToString());
            if (usuario == null)
                return ServiceResult.Fail("Usuario no encontrado.");

            if (!await _userManager.CheckPasswordAsync(usuario, dto.PasswordActual))
                return ServiceResult.Fail("La contraseña actual es incorrecta.", nameof(dto.PasswordActual));

            var nuevoUpper = nuevoEmail.ToUpperInvariant();
            var enUso = await _context.Usuarios
                .AsNoTracking()
                .AnyAsync(u => u.Id != idUsuario && (u.NormalizedEmail == nuevoUpper || u.NormalizedUserName == nuevoUpper));
            if (enUso)
                return ServiceResult.Fail("El correo electrónico ingresado ya está en uso por otra cuenta.", nameof(dto.NuevoEmail));

            if (!_emailDelivery.EstaConfigurado)
            {
                return ServiceResult.Fail("El proveedor SMTP no está configurado en el servidor, por lo que no es posible verificar un cambio de correo en este momento.");
            }

            var token = await _userManager.GenerateChangeEmailTokenAsync(usuario, nuevoEmail);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var encodedEmail = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(nuevoEmail));
            var url = buildConfirmUrl(usuario.Id, encodedEmail, encodedToken);

            var mailRes = await _emailDelivery.EnviarAsync(
                nuevoEmail,
                "Confirmá el cambio de correo electrónico - HairApp",
                $"<p>Hola {HtmlEncoder.Default.Encode(usuario.Nombre)},</p>" +
                $"<p>Para confirmar tu nuevo correo electrónico en HairApp, hacé clic en el siguiente enlace:</p>" +
                $"<p><a href='{HtmlEncoder.Default.Encode(url)}'>Confirmar nuevo correo</a></p>");

            if (!mailRes.Enviado)
                return ServiceResult.Fail(mailRes.MensajeError ?? "No se pudo enviar el correo de verificación al nuevo correo.");

            return ServiceResult.Ok($"Enviamos un enlace de verificación a {nuevoEmail}. El cambio se aplicará una vez confirmado.");
        }

        public async Task<ServiceResult> ConfirmarCambioCorreoAsync(int userId, string encodedEmail, string encodedToken)
        {
            if (userId <= 0 || string.IsNullOrWhiteSpace(encodedEmail) || string.IsNullOrWhiteSpace(encodedToken))
                return ServiceResult.Fail("El enlace de confirmación de cambio de correo es inválido.");

            string nuevoEmail;
            string token;
            try
            {
                nuevoEmail = ClienteService.NormalizarEmail(Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encodedEmail)));
                token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encodedToken));
            }
            catch (FormatException)
            {
                return ServiceResult.Fail("El token de confirmación está dañado o es inválido.");
            }

            if (string.IsNullOrEmpty(nuevoEmail))
                return ServiceResult.Fail("El correo electrónico destino es inválido.");

            var usuario = await _userManager.FindByIdAsync(userId.ToString());
            if (usuario == null || !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                return ServiceResult.Fail("La cuenta no existe o está inactiva.");

            var emailUpper = nuevoEmail.ToUpperInvariant();
            var enUso = await _context.Usuarios.AsNoTracking()
                .AnyAsync(u => u.Id != userId && (u.NormalizedEmail == emailUpper || u.NormalizedUserName == emailUpper));
            if (enUso)
                return ServiceResult.Fail("El correo electrónico ya fue asignado a otra cuenta.");

            var emailAnterior = usuario.Email;
            var resChange = await _userManager.ChangeEmailAsync(usuario, nuevoEmail, token);
            if (!resChange.Succeeded)
                return ServiceResult.Fail("El enlace de verificación es inválido o expiró.");

            await _userManager.SetUserNameAsync(usuario, nuevoEmail);
            await _userManager.UpdateSecurityStampAsync(usuario);

            var idCliente = await _context.Clientes.AsNoTracking()
                .Where(c => c.IdUsuario == userId)
                .Select(c => c.Id)
                .FirstOrDefaultAsync();

            _cuentaAuditoria.AgregarEventoSinGuardar(
                userId,
                AccionesAuditoriaCuenta.CambioCorreoCliente,
                new EventoCicloVidaCuentaPayload
                {
                    IdUsuarioAfectado = userId,
                    IdClienteAfectado = idCliente,
                    EstadoAnterior = usuario.Estado,
                    EstadoNuevo = usuario.Estado,
                    Motivo = $"Cambio verificado de correo ({emailAnterior} -> {nuevoEmail})",
                    Origen = "Autogestion"
                });
            await _context.SaveChangesAsync();

            return ServiceResult.Ok($"Tu correo electrónico se actualizó correctamente a {nuevoEmail}.");
        }

        public async Task<ServiceResult> CambiarContrasenaAsync(int idUsuario, AutogestionCambiarContrasenaDto dto)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return ServiceResult.Fail("Sesión de cliente inválida.");

            var usuario = await _userManager.FindByIdAsync(idUsuario.ToString());
            if (usuario == null)
                return ServiceResult.Fail("Cuenta no encontrada.");

            var res = await _userManager.ChangePasswordAsync(usuario, dto.PasswordActual, dto.NuevaPassword);
            if (!res.Succeeded)
                return ServiceResult.Fail(string.Join(" ", res.Errors.Select(e => e.Description)));

            await _userManager.UpdateSecurityStampAsync(usuario);
            return ServiceResult.Ok("Tu contraseña se actualizó correctamente.");
        }

        public async Task<AutogestionConfiguracionCuentaVm?> ObtenerConfiguracionCuentaAsync(int idUsuario)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return null;

            var activos = await _context.Turnos
                .AsNoTracking()
                .CountAsync(t => t.IdCliente == ctx.IdCliente && EstadosTurno.Activos.Contains(t.Estado));

            var (altaPresencial, altaWeb) = await _cuentaAuditoria.ObtenerAntiguedadClienteAsync(ctx.IdUsuario, ctx.IdCliente);

            return new AutogestionConfiguracionCuentaVm
            {
                Cliente = ctx,
                TieneTurnosActivos = activos > 0,
                CantidadTurnosActivos = activos,
                DiasRestablecimientoCuenta = _options.DiasRestablecimientoCuenta > 0 ? _options.DiasRestablecimientoCuenta : 30,
                FechaAltaPresencialUtc = altaPresencial,
                FechaAltaUsuarioWebUtc = altaWeb
            };
        }

        public async Task<AutogestionReservaPaginaVm?> PrepararReservaClienteAsync(int idUsuario)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return null;

            var hoyLocal = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var peluqueros = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Where(p => p.Usuario != null && p.Usuario.Estado == EstadosRegistro.Activo)
                .OrderBy(p => p.Usuario!.Nombre)
                .ThenBy(p => p.Usuario!.Apellido)
                .Select(p => new PeluqueroDisponibleResumenVm
                {
                    IdPeluquero = p.Id,
                    NombreCompleto = (p.Usuario!.Nombre + " " + p.Usuario.Apellido).Trim(),
                    FotoPerfil = p.Usuario.FotoPerfil,
                    TieneAgendaVigente = p.Agendas!.Any(a =>
                        a.Estado == EstadosRegistro.Activo &&
                        a.FechaDesde <= hoyLocal &&
                        (a.FechaHasta == null || a.FechaHasta >= hoyLocal) &&
                        a.HorariosSemanales!.Any())
                })
                .ToListAsync();

            var inputCrear = new AutogestionReservaTurnoDto
            {
                Fecha = hoyLocal.AddDays(1),
                HoraInicio = new TimeOnly(10, 0)
            };

            var catalogoInicial = await _turnoService.ConsultarCatalogoServiciosClienteAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = inputCrear.Fecha,
                HoraInicio = null,
                AsignacionesSeleccionadas = new List<AsignacionServicioPeluqueroDto>()
            });

            return new AutogestionReservaPaginaVm
            {
                EsEdicion = false,
                TieneHoraInicioDefinida = false,
                Cliente = ctx,
                InputCrear = inputCrear,
                PeluquerosActivos = peluqueros,
                CatalogoInicial = catalogoInicial
            };
        }

        public async Task<AutogestionReservaPaginaVm?> PrepararEdicionClienteAsync(int idUsuario, int idTurno)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null || idTurno <= 0)
                return null;

            var turno = await _context.Turnos
                .AsNoTracking()
                .Include(t => t.Detalles)
                .Include(t => t.ClientePromociones)
                .FirstOrDefaultAsync(t => t.Id_Turno == idTurno && t.IdCliente == ctx.IdCliente);

            var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            if (turno == null ||
                !string.Equals(turno.Estado, EstadosTurno.Reservado, StringComparison.OrdinalIgnoreCase) ||
                turno.Fecha.ToDateTime(turno.Hora_Inicio) <= ahoraLocal)
            {
                return null;
            }

            var peluqueros = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Where(p => p.Usuario != null && p.Usuario.Estado == EstadosRegistro.Activo)
                .OrderBy(p => p.Usuario!.Nombre)
                .ThenBy(p => p.Usuario!.Apellido)
                .Select(p => new PeluqueroDisponibleResumenVm
                {
                    IdPeluquero = p.Id,
                    NombreCompleto = (p.Usuario!.Nombre + " " + p.Usuario.Apellido).Trim(),
                    FotoPerfil = p.Usuario.FotoPerfil,
                    TieneAgendaVigente = p.Agendas!.Any(a =>
                        a.Estado == EstadosRegistro.Activo &&
                        a.FechaDesde <= turno.Fecha &&
                        (a.FechaHasta == null || a.FechaHasta >= turno.Fecha) &&
                        a.HorariosSemanales!.Any())
                })
                .ToListAsync();

            var asignaciones = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                .Select(d => new AsignacionServicioPeluqueroDto
                {
                    IdServicio = d.Id_Servicio,
                    IdPeluquero = d.Id_Peluquero
                })
                .ToList();

            var promoId = (turno.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                .OrderByDescending(cp => cp.IdClientePromocion)
                .Select(cp => (int?)cp.IdPromocion)
                .FirstOrDefault();

            var inputEditar = new AutogestionModificarTurnoDto
            {
                IdTurno = turno.Id_Turno,
                Fecha = turno.Fecha,
                HoraInicio = turno.Hora_Inicio,
                IdPromocionSeleccionada = promoId,
                Observacion = turno.Observacion,
                Asignaciones = asignaciones
            };

            var sim = await _turnoService.SimularReservaClienteAsync(new TurnoSimulacionRequestDto
            {
                IdTurnoExcluir = turno.Id_Turno,
                Fecha = inputEditar.Fecha,
                HoraInicio = inputEditar.HoraInicio,
                IdPromocionSeleccionada = inputEditar.IdPromocionSeleccionada,
                Asignaciones = asignaciones
            }, ctx.IdCliente);

            var catalogoInicial = await _turnoService.ConsultarCatalogoServiciosClienteAsync(new ServicioDisponibilidadRequestDto
            {
                IdTurnoExcluir = turno.Id_Turno,
                Fecha = inputEditar.Fecha,
                HoraInicio = inputEditar.HoraInicio,
                AsignacionesSeleccionadas = asignaciones
            });

            return new AutogestionReservaPaginaVm
            {
                EsEdicion = true,
                IdTurnoEditar = turno.Id_Turno,
                EstadoActual = turno.Estado,
                TieneHoraInicioDefinida = true,
                Cliente = ctx,
                InputEditar = inputEditar,
                PeluquerosActivos = peluqueros,
                CatalogoInicial = catalogoInicial,
                SimulacionInicial = sim
            };
        }

        public async Task<AutogestionMisTurnosVm?> ObtenerMisTurnosAsync(int idUsuario, AutogestionTurnoFiltroDto? filtroRaw)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return null;

            var filtro = filtroRaw ?? new AutogestionTurnoFiltroDto();
            var pagina = filtro.Pagina < 1 ? 1 : filtro.Pagina;
            var tam = filtro.CantidadPorPagina < 1 ? 10 : Math.Min(filtro.CantidadPorPagina, 50);

            var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var turnos = await CargarTurnosPropiosBaseAsync(ctx.IdCliente);
            var resenasInfo = await _resenaService.ObtenerMisResenasAsync(ctx.IdCliente);
            var elegiblesSet = resenasInfo.PendientesResena.Select(p => p.IdTurno).ToHashSet();

            var todos = new List<AutogestionTurnoResumenVm>(turnos.Count);
            foreach (var t in turnos)
            {
                todos.Add(await MapearTurnoResumenAsync(t, ahoraLocal, elegiblesSet));
            }

            var proximos = todos
                .Where(t => EstadosTurno.EsActivo(t.Estado) && t.Fecha.ToDateTime(t.HoraFin) >= ahoraLocal)
                .OrderBy(t => t.Fecha)
                .ThenBy(t => t.HoraInicio)
                .ToList();

            IEnumerable<AutogestionTurnoResumenVm> query = todos;
            if (!string.IsNullOrWhiteSpace(filtro.Estado) && !string.Equals(filtro.Estado, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t => string.Equals(t.Estado, filtro.Estado.Trim(), StringComparison.OrdinalIgnoreCase));
            }

            if (filtro.FechaDesde.HasValue)
            {
                query = query.Where(t => t.Fecha >= filtro.FechaDesde.Value);
            }

            if (filtro.FechaHasta.HasValue)
            {
                query = query.Where(t => t.Fecha <= filtro.FechaHasta.Value);
            }

            if (filtro.IdServicio.HasValue && filtro.IdServicio.Value > 0)
            {
                var idsConSrv = turnos
                    .Where(t => t.Detalles != null && t.Detalles.Any(d => d.Id_Servicio == filtro.IdServicio.Value))
                    .Select(t => t.Id_Turno)
                    .ToHashSet();
                query = query.Where(t => idsConSrv.Contains(t.IdTurno));
            }

            if (!string.IsNullOrWhiteSpace(filtro.Search))
            {
                var term = NormalizarTexto(filtro.Search).ToLowerInvariant();
                query = query.Where(t =>
                    t.IdTurno.ToString().Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    t.Servicios.Any(s => s.ToLowerInvariant().Contains(term)) ||
                    t.Profesionales.Any(p => p.ToLowerInvariant().Contains(term)));
            }

            var filtrados = query.ToList();
            var total = filtrados.Count;
            var totalPages = total == 0 ? 1 : (int)Math.Ceiling(total / (double)tam);
            if (pagina > totalPages) pagina = totalPages;

            var paginaItems = filtrados.Skip((pagina - 1) * tam).Take(tam).ToList();

            return new AutogestionMisTurnosVm
            {
                Filtro = filtro,
                ProximosTurnos = proximos,
                TurnosListado = paginaItems,
                ServiciosFiltro = await _turnoService.BuscarServiciosActivosAsync(),
                Pagina = pagina,
                TotalPaginas = totalPages,
                TotalRegistros = total
            };
        }

        public async Task<List<AutogestionCalendarioEventoVm>> ObtenerEventosCalendarioAsync(int idUsuario, int anio, int mes)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null || anio < 2000 || mes < 1 || mes > 12)
                return new List<AutogestionCalendarioEventoVm>();

            var inicioMes = new DateOnly(anio, mes, 1);
            var finMes = inicioMes.AddMonths(1).AddDays(-1);

            var turnos = await _context.Turnos
                .AsNoTracking()
                .Where(t => t.IdCliente == ctx.IdCliente && t.Fecha >= inicioMes && t.Fecha <= finMes)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .OrderBy(t => t.Fecha)
                .ThenBy(t => t.Hora_Inicio)
                .ToListAsync();

            return turnos.Select(t =>
            {
                var servicios = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Servicio?.Nombre)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct();
                var profs = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Peluquero?.Usuario != null ? $"{d.Peluquero.Usuario.Nombre} {d.Peluquero.Usuario.Apellido}".Trim() : null)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct();

                var colorCss = t.Estado switch
                {
                    EstadosTurno.Reservado => "ev-reservado",
                    EstadosTurno.Confirmado => "ev-confirmado",
                    EstadosTurno.EnProceso => "ev-proceso",
                    EstadosTurno.Concluido or EstadosTurno.ConcluidoConTardanza => "ev-concluido",
                    EstadosTurno.Cancelado => "ev-cancelado",
                    _ => "ev-ausente"
                };

                var srvTxt = string.Join(", ", servicios);
                return new AutogestionCalendarioEventoVm
                {
                    IdTurno = t.Id_Turno,
                    Titulo = $"{t.Hora_Inicio:HH:mm} {srvTxt}".Trim(),
                    FechaIso = t.Fecha.ToString("yyyy-MM-dd"),
                    HoraInicio = t.Hora_Inicio.ToString("HH:mm"),
                    HoraFin = t.Hora_Fin.ToString("HH:mm"),
                    Estado = t.Estado,
                    ColorCss = colorCss,
                    ServiciosResumen = srvTxt,
                    ProfesionalesResumen = string.Join(", ", profs),
                    UrlDetalle = $"/Autogestion/DetalleTurno/{t.Id_Turno}"
                };
            }).ToList();
        }

        public async Task<AutogestionDetalleTurnoVm?> ObtenerDetalleTurnoAsync(int idUsuario, int idTurno)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null || idTurno <= 0)
                return null;

            var t = await _context.Turnos
                .AsNoTracking()
                .Where(x => x.Id_Turno == idTurno && x.IdCliente == ctx.IdCliente)
                .Include(x => x.Cliente!)
                    .ThenInclude(c => c.Usuario)
                .Include(x => x.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .Include(x => x.Detalles!)
                    .ThenInclude(d => d.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .Include(x => x.ClientePromociones!)
                    .ThenInclude(cp => cp.Promocion)
                .Include(x => x.Ventas!)
                    .ThenInclude(v => v.Detalles!)
                        .ThenInclude(vd => vd.Servicio)
                .Include(x => x.Reseñas)
                .FirstOrDefaultAsync();

            if (t == null)
                return null;

            var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var ventaActiva = (t.Ventas ?? Enumerable.Empty<VentaTurno>())
                .Where(v => v.Estado != EstadosVentaTurno.Anulada)
                .OrderByDescending(v => v.IdVentaTurno)
                .FirstOrDefault();

            var detallesServicios = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                .OrderBy(d => d.Servicio?.Nombre)
                .Select(d => new TurnoDetalleServicioVm
                {
                    IdServicio = d.Id_Servicio,
                    NombreServicio = d.Servicio?.Nombre ?? $"Servicio #{d.Id_Servicio}",
                    Precio = d.Servicio?.Precio ?? 0m,
                    Duracion = d.Servicio?.Duracion ?? 0,
                    IdPeluquero = d.Id_Peluquero,
                    NombrePeluquero = d.Peluquero?.Usuario != null
                        ? $"{d.Peluquero.Usuario.Nombre} {d.Peluquero.Usuario.Apellido}".Trim()
                        : $"Peluquero #{d.Id_Peluquero}"
                })
                .ToList();

            var subtotal = ventaActiva?.Subtotal ?? detallesServicios.Sum(d => d.Precio);
            var cotAudit = await ObtenerCotizacionAuditadaTurnoAsync(t.Id_Turno);

            var cpAsociada = (t.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                .OrderByDescending(cp => cp.IdClientePromocion)
                .FirstOrDefault();

            var descuento = ventaActiva?.Descuento ?? cotAudit.Descuento ?? 0m;
            var total = ventaActiva?.Total ?? cotAudit.TotalEstimado ?? Math.Max(0m, subtotal - descuento);
            var promoNombre = cpAsociada?.Promocion?.Nombre ?? cotAudit.PromocionNombre;

            var esFuturo = t.Fecha.ToDateTime(t.Hora_Inicio) > ahoraLocal;
            var esReservado = string.Equals(t.Estado, EstadosTurno.Reservado, StringComparison.OrdinalIgnoreCase);

            var resenasInfo = await _resenaService.ObtenerMisResenasAsync(ctx.IdCliente);
            var yaTieneResena = t.Reseñas?.Any() ?? false;
            var puedeResenar = !yaTieneResena && resenasInfo.PendientesResena.Any(p => p.IdTurno == t.Id_Turno);

            var detalle = new TurnoDetalleVm
            {
                DuracionTotalMinutos = (int)(t.Hora_Fin.ToTimeSpan() - t.Hora_Inicio.ToTimeSpan()).TotalMinutes,
                Turno = new TurnoItemVm
                {
                    IdTurno = t.Id_Turno,
                    IdCliente = t.IdCliente,
                    ClienteNombreCompleto = ctx.NombreCompleto,
                    Fecha = t.Fecha,
                    HoraInicio = t.Hora_Inicio,
                    HoraFin = t.Hora_Fin,
                    Estado = t.Estado,
                    SituacionTemporal = SituacionTemporalTurno.Calcular(t.Estado, t.Fecha, t.Hora_Inicio, t.Hora_Fin, ahoraLocal),
                    Observacion = t.Observacion,
                    Detalles = detallesServicios,
                    ImporteEstimado = subtotal,
                    DescuentoEstimado = descuento,
                    ImporteFinal = total,
                    TieneVentaRegistrada = ventaActiva != null,
                    PuedeModificar = esReservado && esFuturo,
                    PuedeCancelar = esReservado && esFuturo
                },
                PromocionAsociadaId = cpAsociada?.IdPromocion,
                PromocionAsociadaNombre = promoNombre,
                Venta = ventaActiva == null
                    ? null
                    : new VentaTurnoResumenVm
                    {
                        IdVentaTurno = ventaActiva.IdVentaTurno,
                        FechaHoraUtc = ventaActiva.FechaHora,
                        FechaHoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(ventaActiva.FechaHora),
                        Comprobante = ventaActiva.Comprobante,
                        Sena = ventaActiva.Seña,
                        Subtotal = ventaActiva.Subtotal,
                        Descuento = ventaActiva.Descuento,
                        Total = ventaActiva.Total,
                        Estado = ventaActiva.Estado,
                        Detalles = (ventaActiva.Detalles ?? Enumerable.Empty<VentaDetalle>())
                            .OrderBy(vd => vd.IdVentaDetalle)
                            .Select(vd => new VentaDetalleItemVm
                            {
                                IdVentaDetalle = vd.IdVentaDetalle,
                                IdServicio = vd.IdServicio,
                                NombreServicio = vd.Servicio?.Nombre ?? $"Servicio #{vd.IdServicio}",
                                PrecioServicio = vd.PrecioServicio
                            })
                            .ToList()
                    }
            };

            return new AutogestionDetalleTurnoVm
            {
                Detalle = detalle,
                PromocionTrazableAuditoria = promoNombre,
                FechaRegistroAuditoriaUtc = cotAudit.FechaCreacionUtc,
                PuedeModificar = esReservado && esFuturo,
                PuedeCancelar = esReservado && esFuturo,
                YaTieneResena = yaTieneResena,
                PuedeResenar = puedeResenar
            };
        }

        private static AutogestionHistorialServicioItemVm MapearHistorialItem(Turno t, HashSet<int> elegiblesResena)
        {
            var venta = (t.Ventas ?? Enumerable.Empty<VentaTurno>())
                .Where(v => v.Estado != EstadosVentaTurno.Anulada)
                .OrderByDescending(v => v.IdVentaTurno)
                .FirstOrDefault();

            var promo = (t.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                .Select(cp => cp.Promocion?.Nombre)
                .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

            var yaResenado = t.Reseñas?.Any() ?? false;
            var realizado = EstadosTurno.EsFinalizado(t.Estado);

            return new AutogestionHistorialServicioItemVm
            {
                IdTurno = t.Id_Turno,
                Fecha = t.Fecha,
                HoraInicio = t.Hora_Inicio,
                HoraFin = t.Hora_Fin,
                EstadoTurno = t.Estado,
                FueRealizado = realizado,
                Servicios = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Servicio?.Nombre)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n!)
                    .Distinct()
                    .ToList(),
                Profesionales = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Peluquero?.Usuario != null ? $"{d.Peluquero.Usuario.Nombre} {d.Peluquero.Usuario.Apellido}".Trim() : null)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n!)
                    .Distinct()
                    .ToList(),
                Importe = venta?.Total ?? (t.Detalles?.Sum(d => d.Servicio?.Precio ?? 0m) ?? 0m),
                Descuento = venta?.Descuento ?? 0m,
                EsImporteDefinitivo = venta != null,
                PromocionAplicada = promo,
                YaTieneResena = yaResenado,
                PuedeResenar = realizado && !yaResenado && elegiblesResena.Contains(t.Id_Turno)
            };
        }

        public async Task<List<AutogestionHistorialServicioItemVm>> ObtenerHistorialServiciosAsync(int idUsuario)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return new List<AutogestionHistorialServicioItemVm>();

            var turnos = await CargarTurnosPropiosBaseAsync(ctx.IdCliente);
            var resenasInfo = await _resenaService.ObtenerMisResenasAsync(ctx.IdCliente);
            var elegiblesSet = resenasInfo.PendientesResena.Select(p => p.IdTurno).ToHashSet();

            return turnos.Select(t => MapearHistorialItem(t, elegiblesSet)).ToList();
        }

        public async Task<AutogestionMisPromocionesVm?> ObtenerMisPromocionesAsync(int idUsuario)
        {
            var ctx = await ObtenerContextoClienteAsync(idUsuario);
            if (ctx == null)
                return null;

            return await ObtenerMisPromocionesPorClienteIdAsync(ctx.IdCliente);
        }

        private async Task<AutogestionMisPromocionesVm> ObtenerMisPromocionesPorClienteIdAsync(int idCliente)
        {
            var hoyLocal = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            // 1. Promociones generales (sin filas en ClientePromocion), activas y vigentes hoy
            var generalesRaw = await _context.Promociones
                .AsNoTracking()
                .Where(p => p.Estado == EstadosRegistro.Activo &&
                            p.FechaInicio <= hoyLocal &&
                            p.FechaFin >= hoyLocal &&
                            !p.ClientePromociones!.Any() &&
                            p.PromoServicios!.Any() &&
                            p.PromoServicios!.All(ps => ps.Servicio != null && ps.Servicio.Estado == EstadosRegistro.Activo))
                .OrderBy(p => p.FechaFin)
                .ThenBy(p => p.Nombre)
                .Select(p => new
                {
                    p.Id_Promocion,
                    p.Nombre,
                    p.Descripcion,
                    p.TipoDescuento,
                    p.Valor,
                    p.FechaInicio,
                    p.FechaFin,
                    Servicios = p.PromoServicios!.Select(ps => ps.Servicio!.Nombre).ToList()
                })
                .ToListAsync();

            var generales = generalesRaw.Select(p =>
            {
                var tipoNorm = TiposDescuentoPromocion.Normalizar(p.TipoDescuento);
                var esPorc = tipoNorm == TiposDescuentoPromocion.Porcentual;
                var srvs = p.Servicios.Distinct().OrderBy(n => n).ToList();
                return new AutogestionPromocionVm
                {
                    IdPromocion = p.Id_Promocion,
                    Nombre = p.Nombre,
                    Descripcion = p.Descripcion,
                    TipoDescuento = p.TipoDescuento,
                    Valor = p.Valor,
                    EtiquetaDescuento = esPorc ? $"{p.Valor:0.##}% OFF" : $"${p.Valor:N2} OFF",
                    FechaInicio = p.FechaInicio,
                    FechaFin = p.FechaFin,
                    ServiciosIncluidos = srvs,
                    RequiereComboCompleto = srvs.Count > 1,
                    EsPersonalizada = false,
                    EstadoBeneficio = "Disponible (General)",
                    EsVigenteHoy = true
                };
            }).ToList();

            // 2. Beneficios individuales exclusivamente del cliente autenticado
            var personalesRaw = await _context.ClientePromociones
                .AsNoTracking()
                .Where(cp => cp.IdCliente == idCliente && cp.Promocion != null)
                .Include(cp => cp.Promocion!)
                    .ThenInclude(p => p.PromoServicios!)
                        .ThenInclude(ps => ps.Servicio)
                .OrderByDescending(cp => cp.FechaAsignacion)
                .ThenByDescending(cp => cp.IdClientePromocion)
                .ToListAsync();

            var disponibles = new List<AutogestionPromocionVm>();
            var historial = new List<AutogestionPromocionVm>();

            foreach (var cp in personalesRaw)
            {
                var p = cp.Promocion!;
                var tipoNorm = TiposDescuentoPromocion.Normalizar(p.TipoDescuento);
                var esPorc = tipoNorm == TiposDescuentoPromocion.Porcentual;
                var srvs = (p.PromoServicios ?? Enumerable.Empty<PromoServicio>())
                    .Select(ps => ps.Servicio?.Nombre)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n!)
                    .Distinct()
                    .OrderBy(n => n)
                    .ToList();

                var vigente = p.Estado == EstadosRegistro.Activo && p.FechaInicio <= hoyLocal && p.FechaFin >= hoyLocal;
                var estadoTexto = cp.Estado switch
                {
                    EstadosClientePromocion.Disponible when !vigente => EstadosClientePromocion.Vencida,
                    EstadosClientePromocion.Disponible => "Disponible",
                    EstadosClientePromocion.Reservada => "Asociada a un turno",
                    EstadosClientePromocion.Utilizada => "Utilizada",
                    _ => cp.Estado
                };

                var item = new AutogestionPromocionVm
                {
                    IdPromocion = p.Id_Promocion,
                    Nombre = p.Nombre,
                    Descripcion = p.Descripcion,
                    TipoDescuento = p.TipoDescuento,
                    Valor = p.Valor,
                    EtiquetaDescuento = esPorc ? $"{p.Valor:0.##}% OFF" : $"${p.Valor:N2} OFF",
                    FechaInicio = p.FechaInicio,
                    FechaFin = p.FechaFin,
                    ServiciosIncluidos = srvs,
                    RequiereComboCompleto = srvs.Count > 1,
                    EsPersonalizada = true,
                    EstadoBeneficio = estadoTexto,
                    FechaAsignacion = cp.FechaAsignacion,
                    IdTurnoAsociado = cp.IdTurno,
                    EsVigenteHoy = vigente
                };

                if (cp.Estado == EstadosClientePromocion.Disponible && cp.IdTurno == null && vigente)
                {
                    disponibles.Add(item);
                }
                else
                {
                    historial.Add(item);
                }
            }

            return new AutogestionMisPromocionesVm
            {
                PromocionesGenerales = generales,
                BeneficiosDisponibles = disponibles,
                HistorialBeneficios = historial
            };
        }
    }
}

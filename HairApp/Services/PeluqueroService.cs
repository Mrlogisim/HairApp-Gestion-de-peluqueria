using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    public class PeluqueroService
    {
        private readonly ApplicationDbContext _context;
        private readonly RolService _rolService;
        private readonly UserManager<Usuario> _userManager;
        private readonly AuditoriaService _auditoriaService;
        private readonly AgendaPeluqueroService _agendaService;

        public PeluqueroService(
            ApplicationDbContext context,
            RolService rolService,
            UserManager<Usuario> userManager,
            AuditoriaService auditoriaService,
            AgendaPeluqueroService agendaService)
        {
            _context = context;
            _rolService = rolService;
            _userManager = userManager;
            _auditoriaService = auditoriaService;
            _agendaService = agendaService;
        }

        private IQueryable<Peluquero> ConUsuario() => _context.Peluqueros.Include(p => p.Usuario);

        private static string NormalizarTexto(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return string.Empty;
            return Regex.Replace(texto.Trim(), @"\s+", " ");
        }

        private static string? TrimOrNull(string? texto)
        {
            var t = NormalizarTexto(texto);
            return string.IsNullOrEmpty(t) ? null : t;
        }

        public static string NormalizarDni(string? dni)
        {
            if (string.IsNullOrWhiteSpace(dni))
                return string.Empty;
            return Regex.Replace(dni.Trim(), @"[\s\.\-]", string.Empty).ToUpperInvariant();
        }

        public static string NormalizarTelefonoParaGuardar(string? telefono)
        {
            if (string.IsNullOrWhiteSpace(telefono))
                return string.Empty;
            return Regex.Replace(telefono.Trim(), @"\s+", " ");
        }

        public static string SoloDigitos(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return string.Empty;
            return Regex.Replace(texto, @"\D", string.Empty);
        }

        public static string NormalizarEmail(string? email) =>
            string.IsNullOrWhiteSpace(email) ? string.Empty : email.Trim().ToLowerInvariant();

        private static string? NormalizarEstado(string? estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
                return EstadosRegistro.Activo;

            var t = estado.Trim();
            if (string.Equals(t, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                return EstadosRegistro.Activo;
            if (string.Equals(t, EstadosRegistro.Inactivo, StringComparison.OrdinalIgnoreCase))
                return EstadosRegistro.Inactivo;

            return null;
        }

        private static int? NormalizarUsuarioAuditoria(int? idUsuario) =>
            idUsuario is > 0 ? idUsuario : null;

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

            if (!(limpia.StartsWith("/", StringComparison.Ordinal) ||
                  limpia.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                  limpia.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
            {
                error = "La foto de perfil debe ser una ruta interna válida o una URL http/https.";
                return null;
            }

            return limpia;
        }

        private static bool EsEmailValido(string email) =>
            !string.IsNullOrWhiteSpace(email) && new EmailAddressAttribute().IsValid(email);

        private async Task<(bool Ok, string? Error)> ValidarCamposComunesAsync(
            string nombreRaw,
            string apellidoRaw,
            string dniRaw,
            string telefonoRaw,
            string emailRaw,
            decimal comision,
            DateOnly? fechaContratacion,
            string? fotoPerfilRaw)
        {
            var nombre = NormalizarTexto(nombreRaw);
            var apellido = NormalizarTexto(apellidoRaw);
            var dni = NormalizarDni(dniRaw);
            var telefono = NormalizarTelefonoParaGuardar(telefonoRaw);
            var telDigitos = SoloDigitos(telefono);
            var email = NormalizarEmail(emailRaw);

            if (string.IsNullOrEmpty(nombre) || nombre.Length > 100)
                return (false, "El nombre es obligatorio y no debe superar los 100 caracteres.");

            if (string.IsNullOrEmpty(apellido) || apellido.Length > 100)
                return (false, "El apellido es obligatorio y no debe superar los 100 caracteres.");

            if (string.IsNullOrEmpty(dni) || dni.Length < 6 || dni.Length > 20 || !Regex.IsMatch(dni, @"^[A-Z0-9]+$"))
                return (false, "El DNI ingresado no tiene un formato válido (entre 6 y 20 caracteres alfanuméricos sin espacios).");

            if (string.IsNullOrEmpty(telefono) || telefono.Length > 30 || telDigitos.Length < 6 || !Regex.IsMatch(telefono, @"^[\d\s\+\-\(\)]+$"))
                return (false, "El teléfono ingresado no tiene un formato válido (al menos 6 dígitos).");

            if (!EsEmailValido(email) || email.Length > 254)
                return (false, "El correo electrónico ingresado no tiene un formato válido.");

            if (comision < 0m || comision > 100m)
                return (false, "El porcentaje de comisión debe estar comprendido entre 0 y 100%.");

            if (fechaContratacion.HasValue && fechaContratacion.Value < new DateOnly(1950, 1, 1))
                return (false, "La fecha de contratación no es válida.");

            ValidarFotoPerfilUrl(fotoPerfilRaw, out var fotoErr);
            if (fotoErr != null)
                return (false, fotoErr);

            return (true, null);
        }

        // ------------------------------------------------------------------
        // Consultas heredadas compatibles + Búsqueda completa
        // ------------------------------------------------------------------
        public async Task<(List<Peluquero> Peluqueros, int TotalCount, int TotalPages)> ObtenerPaginadosAsync(
            int pagina = 1,
            int cantidadPorPagina = 10,
            string? search = null,
            bool? activo = null)
        {
            if (pagina < 1) pagina = 1;
            if (cantidadPorPagina < 1) cantidadPorPagina = 10;

            var query = ConUsuario().AsNoTracking().AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = NormalizarTexto(search).ToLowerInvariant();
                var dig = SoloDigitos(search);
                query = query.Where(p =>
                    p.Usuario!.Nombre.ToLower().Contains(term) ||
                    p.Usuario.Apellido.ToLower().Contains(term) ||
                    (p.Usuario.Nombre + " " + p.Usuario.Apellido).ToLower().Contains(term) ||
                    (p.Usuario.Dni != null && (p.Usuario.Dni.ToLower().Contains(term) || (!string.IsNullOrEmpty(dig) && p.Usuario.Dni.Contains(dig)))) ||
                    (p.Usuario.Telefono != null && p.Usuario.Telefono.ToLower().Contains(term)) ||
                    (p.Usuario.Email != null && p.Usuario.Email.ToLower().Contains(term)));
            }

            if (activo.HasValue)
            {
                query = activo.Value
                    ? query.Where(p => p.Usuario!.Estado == EstadosRegistro.Activo)
                    : query.Where(p => p.Usuario!.Estado != EstadosRegistro.Activo);
            }

            var totalCount = await query.CountAsync();
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)cantidadPorPagina);
            if (pagina > totalPages) pagina = totalPages;

            var peluqueros = await query
                .OrderBy(p => p.Usuario!.Apellido)
                .ThenBy(p => p.Usuario!.Nombre)
                .Skip((pagina - 1) * cantidadPorPagina)
                .Take(cantidadPorPagina)
                .ToListAsync();

            return (peluqueros, totalCount, totalPages);
        }

        public async Task<List<Peluquero>> ObtenerTodosAsync(bool? activo = null)
        {
            var query = ConUsuario().AsNoTracking().AsQueryable();
            if (activo.HasValue)
            {
                query = activo.Value
                    ? query.Where(p => p.Usuario!.Estado == EstadosRegistro.Activo)
                    : query.Where(p => p.Usuario!.Estado != EstadosRegistro.Activo);
            }

            return await query
                .OrderBy(p => p.Usuario!.Apellido)
                .ThenBy(p => p.Usuario!.Nombre)
                .ToListAsync();
        }

        public Task<List<Peluquero>> ObtenerActivosAsync() => ObtenerTodosAsync(true);

        public async Task<List<LandingProfesionalVm>> ObtenerProfesionalesPublicosAsync()
        {
            var filas = await _context.Peluqueros
                .AsNoTracking()
                .Where(p => p.Usuario != null && p.Usuario.Estado == EstadosRegistro.Activo)
                .OrderBy(p => p.Usuario!.Nombre)
                .ThenBy(p => p.Usuario!.Apellido)
                .ThenBy(p => p.Id)
                .Select(p => new
                {
                    p.Id,
                    p.Usuario!.Nombre,
                    p.Usuario.Apellido,
                    p.Descripcion,
                    p.Usuario.FotoPerfil,
                    Servicios = p.PeluqueroServicios!
                        .Where(ps => ps.Servicio != null && ps.Servicio.Estado == EstadosRegistro.Activo)
                        .OrderBy(ps => ps.Servicio!.Nombre)
                        .Select(ps => ps.Servicio!.Nombre)
                        .ToList()
                })
                .ToListAsync();

            return filas.Select(f =>
            {
                var nom = (f.Nombre ?? string.Empty).Trim();
                var ape = (f.Apellido ?? string.Empty).Trim();
                var ini1 = nom.Length > 0 ? nom[..1].ToUpperInvariant() : string.Empty;
                var ini2 = ape.Length > 0 ? ape[..1].ToUpperInvariant() : string.Empty;
                var iniciales = string.IsNullOrEmpty(ini1 + ini2) ? "HP" : ini1 + ini2;

                return new LandingProfesionalVm
                {
                    IdPeluquero = f.Id,
                    Nombre = nom,
                    Apellido = ape,
                    NombreCompleto = $"{nom} {ape}".Trim(),
                    Iniciales = iniciales,
                    Descripcion = string.IsNullOrWhiteSpace(f.Descripcion) ? null : f.Descripcion.Trim(),
                    FotoPerfil = f.FotoPerfil,
                    ServiciosActivos = f.Servicios.Distinct().ToList()
                };
            }).ToList();
        }

        public async Task<Peluquero?> ObtenerPorIdAsync(int id) =>
            await ConUsuario().FirstOrDefaultAsync(p => p.Id == id);

        public async Task<bool> ExisteAsync(int id) =>
            await _context.Peluqueros.AsNoTracking().AnyAsync(p => p.Id == id);

        public async Task<PeluqueroListadoVm> BuscarPeluquerosAsync(PeluqueroFiltroDto filtro)
        {
            var pagina = filtro.Pagina < 1 ? 1 : filtro.Pagina;
            var tamPagina = filtro.CantidadPorPagina < 1 ? 10 : filtro.CantidadPorPagina;
            var estado = string.IsNullOrWhiteSpace(filtro.Estado) ? EstadosRegistro.Activo : filtro.Estado.Trim();
            var hoyLocal = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            var query = _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Include(p => p.PeluqueroServicios!)
                    .ThenInclude(ps => ps.Servicio)
                .Include(p => p.Agendas!)
                    .ThenInclude(a => a.HorariosSemanales)
                .AsQueryable();

            if (!string.Equals(estado, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                var estadoLower = estado.ToLowerInvariant();
                query = query.Where(p => p.Usuario != null && p.Usuario.Estado.ToLower() == estadoLower);
            }

            if (filtro.IdServicio.HasValue && filtro.IdServicio.Value > 0)
            {
                var idSrv = filtro.IdServicio.Value;
                query = query.Where(p => p.PeluqueroServicios!.Any(ps => ps.ServicioId == idSrv));
            }

            // Cargar proyección en memoria si Search contiene dígitos para respetar normalización de teléfono/DNI sin limitar SQL
            var filtrados = await query
                .OrderByDescending(p => p.Usuario!.Estado == EstadosRegistro.Activo)
                .ThenBy(p => p.Usuario!.Apellido)
                .ThenBy(p => p.Usuario!.Nombre)
                .ThenBy(p => p.Id)
                .ToListAsync();

            if (!string.IsNullOrWhiteSpace(filtro.Search))
            {
                var rawSearch = filtro.Search.Trim();
                var term = NormalizarTexto(rawSearch).ToLowerInvariant();
                var contieneArroba = rawSearch.Contains('@');
                var esPatronNumericoTelefono = !contieneArroba && Regex.IsMatch(rawSearch, @"^[\d\s\+\-\(\)\.]+$");
                var dniNorm = !contieneArroba ? NormalizarDni(rawSearch) : string.Empty;
                var telDig = esPatronNumericoTelefono ? SoloDigitos(rawSearch) : string.Empty;
                var esId = int.TryParse(rawSearch, out var idBuscado);

                filtrados = filtrados.Where(p =>
                {
                    var u = p.Usuario;
                    if (u == null) return false;
                    var fullName = $"{u.Nombre} {u.Apellido}".ToLowerInvariant();
                    var revName = $"{u.Apellido} {u.Nombre}".ToLowerInvariant();

                    if (esId && (p.Id == idBuscado || u.Id == idBuscado)) return true;
                    if (fullName.Contains(term) || revName.Contains(term)) return true;
                    if (u.Email != null && u.Email.ToLowerInvariant().Contains(term)) return true;
                    if (!string.IsNullOrEmpty(dniNorm) && u.Dni != null && NormalizarDni(u.Dni).Contains(dniNorm)) return true;
                    if (!string.IsNullOrEmpty(telDig) && u.Telefono != null && SoloDigitos(u.Telefono).Contains(telDig)) return true;
                    if (u.Telefono != null && u.Telefono.ToLowerInvariant().Contains(term)) return true;
                    if (p.PeluqueroServicios != null && p.PeluqueroServicios.Any(ps => ps.Servicio != null && ps.Servicio.Nombre.ToLowerInvariant().Contains(term)))
                        return true;

                    return false;
                }).ToList();
            }

            var totalCount = filtrados.Count;
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)tamPagina);
            if (pagina > totalPages) pagina = totalPages;

            var pageItems = filtrados
                .Skip((pagina - 1) * tamPagina)
                .Take(tamPagina)
                .Select(p =>
                {
                    var todasAgendas = (p.Agendas ?? Enumerable.Empty<AgendaPeluquero>()).ToList();
                    var agendasActivas = todasAgendas
                        .Where(a => a.Estado == EstadosRegistro.Activo)
                        .ToList();
                    var situaciones = agendasActivas
                        .Select(a => SituacionTemporalAgenda.Calcular(a.Estado, a.FechaDesde, a.FechaHasta, hoyLocal))
                        .ToList();
                    var tieneVigente = agendasActivas.Any(a =>
                        a.FechaDesde <= hoyLocal &&
                        (a.FechaHasta == null || a.FechaHasta >= hoyLocal) &&
                        (a.HorariosSemanales?.Any() ?? false));
                    var situacionResumen = tieneVigente
                        ? SituacionTemporalAgenda.Vigente
                        : situaciones.Contains(SituacionTemporalAgenda.Programada)
                            ? SituacionTemporalAgenda.Programada
                            : situaciones.Contains(SituacionTemporalAgenda.Finalizada)
                                ? SituacionTemporalAgenda.Finalizada
                                : todasAgendas.Count > 0 ? SituacionTemporalAgenda.Inactiva : "Sin agenda";
                    var servicios = (p.PeluqueroServicios ?? Enumerable.Empty<PeluqueroServicio>())
                        .Where(ps => ps.Servicio != null)
                        .Select(ps => ps.Servicio!.Nombre)
                        .OrderBy(n => n)
                        .ToList();

                    return new PeluqueroItemVm
                    {
                        IdPeluquero = p.Id,
                        IdUsuario = p.IdUsuario,
                        NombreCompleto = $"{p.Usuario!.Nombre} {p.Usuario.Apellido}".Trim(),
                        Dni = p.Usuario.Dni,
                        Telefono = p.Usuario.Telefono,
                        Email = p.Usuario.Email,
                        FotoPerfil = p.Usuario.FotoPerfil,
                        Comision = p.Comision,
                        FechaContratacion = p.FechaContratacion,
                        Estado = p.Usuario.Estado,
                        CantidadServicios = servicios.Count,
                        NombresServicios = servicios,
                        TieneAgendaVigente = tieneVigente,
                        CantidadAgendasActivas = agendasActivas.Count,
                        CantidadAgendasTotal = todasAgendas.Count,
                        SituacionAgendaResumen = situacionResumen
                    };
                })
                .ToList();

            var totalActivos = await _context.Peluqueros.AsNoTracking()
                .CountAsync(p => p.Usuario != null && p.Usuario.Estado == EstadosRegistro.Activo);
            var totalInactivos = await _context.Peluqueros.AsNoTracking()
                .CountAsync(p => p.Usuario != null && p.Usuario.Estado != EstadosRegistro.Activo);
            var serviciosDisp = await _context.Servicios.AsNoTracking()
                .Where(s => s.Estado == EstadosRegistro.Activo)
                .OrderBy(s => s.Nombre)
                .ToListAsync();

            return new PeluqueroListadoVm
            {
                Items = pageItems,
                Filtro = new PeluqueroFiltroDto
                {
                    Search = filtro.Search,
                    Estado = estado,
                    IdServicio = filtro.IdServicio,
                    Pagina = pagina,
                    CantidadPorPagina = tamPagina
                },
                TotalCount = totalCount,
                TotalPages = totalPages,
                TotalActivos = totalActivos,
                TotalInactivos = totalInactivos,
                ServiciosDisponibles = serviciosDisp
            };
        }

        private async Task<PeluqueroDetalleVm?> MapearDetalleAsync(Peluquero? pel)
        {
            if (pel?.Usuario == null)
                return null;

            var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var horaActualLocal = TimeOnly.FromDateTime(ahoraLocal);

            var agendas = await _agendaService.ObtenerAgendaPeluqueroAsync(pel.Id);
            var turnosFuturos = await _context.TurnoDetalles
                .AsNoTracking()
                .Where(td => td.Id_Peluquero == pel.Id &&
                             td.Turno != null &&
                             (td.Turno.Estado == "Reservado" || td.Turno.Estado == "Confirmado") &&
                             (td.Turno.Fecha > hoyLocal ||
                              (td.Turno.Fecha == hoyLocal && td.Turno.Hora_Fin > horaActualLocal)))
                .Select(td => td.Id_Turno)
                .Distinct()
                .CountAsync();

            return new PeluqueroDetalleVm
            {
                IdPeluquero = pel.Id,
                IdUsuario = pel.IdUsuario,
                Nombre = pel.Usuario.Nombre,
                Apellido = pel.Usuario.Apellido,
                Dni = pel.Usuario.Dni,
                Telefono = pel.Usuario.Telefono,
                Email = pel.Usuario.Email,
                FotoPerfil = pel.Usuario.FotoPerfil,
                Estado = pel.Usuario.Estado,
                FechaContratacion = pel.FechaContratacion,
                Descripcion = pel.Descripcion,
                Comision = pel.Comision,
                TieneAgendaVigente = agendas.Any(a => a.EstaVigenteHoy && a.HorariosSemanales.Count > 0),
                CantidadTurnosFuturosActivos = turnosFuturos,
                Servicios = (pel.PeluqueroServicios ?? Enumerable.Empty<PeluqueroServicio>())
                    .Where(ps => ps.Servicio != null)
                    .OrderBy(ps => ps.Servicio!.Nombre)
                    .Select(ps => new PeluqueroServicioResumenVm
                    {
                        IdServicio = ps.ServicioId,
                        Nombre = ps.Servicio!.Nombre,
                        Precio = ps.Servicio.Precio,
                        Duracion = ps.Servicio.Duracion,
                        Estado = ps.Servicio.Estado
                    })
                    .ToList(),
                Agendas = agendas
            };
        }

        public async Task<PeluqueroDetalleVm?> ObtenerPeluqueroPorIdAsync(
            int idPeluquero,
            int? idUsuarioAuditor = null,
            bool registrarAuditoriaConsulta = false)
        {
            if (idPeluquero <= 0)
                return null;

            var pel = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Include(p => p.PeluqueroServicios!)
                    .ThenInclude(ps => ps.Servicio)
                .FirstOrDefaultAsync(p => p.Id == idPeluquero);

            var detalle = await MapearDetalleAsync(pel);
            if (detalle != null && registrarAuditoriaConsulta)
            {
                await _auditoriaService.RegistrarAsync(
                    NormalizarUsuarioAuditoria(idUsuarioAuditor),
                    "Consulta",
                    "Peluquero",
                    ResultadosAuditoria.Exito,
                    $"Consulta de detalle del peluquero #{detalle.IdPeluquero} ({detalle.Nombre} {detalle.Apellido}).");
            }

            return detalle;
        }

        // ------------------------------------------------------------------
        // Prevención de duplicados (DNI/Tel entre Peluqueros; Email en Identity)
        // ------------------------------------------------------------------
        public async Task<bool> ExisteDniAsync(string dni, int idPeluqueroExcluir = 0)
        {
            var dniNorm = NormalizarDni(dni);
            if (string.IsNullOrEmpty(dniNorm)) return false;

            var dnis = await _context.Peluqueros
                .AsNoTracking()
                .Where(p => p.Id != idPeluqueroExcluir && p.Usuario != null && p.Usuario.Dni != null)
                .Select(p => p.Usuario!.Dni!)
                .ToListAsync();

            return dnis.Any(d => NormalizarDni(d) == dniNorm);
        }

        public async Task<bool> ExisteTelefonoAsync(string telefono, int idPeluqueroExcluir = 0)
        {
            var telDig = SoloDigitos(telefono);
            var telNorm = NormalizarTelefonoParaGuardar(telefono).ToLowerInvariant();
            if (string.IsNullOrEmpty(telNorm)) return false;

            var telefonos = await _context.Peluqueros
                .AsNoTracking()
                .Where(p => p.Id != idPeluqueroExcluir && p.Usuario != null && p.Usuario.Telefono != null)
                .Select(p => p.Usuario!.Telefono!)
                .ToListAsync();

            return telefonos.Any(t =>
                (!string.IsNullOrEmpty(telDig) && SoloDigitos(t) == telDig) ||
                NormalizarTelefonoParaGuardar(t).ToLowerInvariant() == telNorm);
        }

        public async Task<bool> ExisteEmailAsync(string email, int idPeluqueroExcluir = 0)
        {
            var emailUpper = NormalizarEmail(email).ToUpperInvariant();
            if (string.IsNullOrEmpty(emailUpper)) return false;

            int idUsuarioExcluir = 0;
            if (idPeluqueroExcluir > 0)
            {
                idUsuarioExcluir = await _context.Peluqueros
                    .AsNoTracking()
                    .Where(p => p.Id == idPeluqueroExcluir)
                    .Select(p => p.IdUsuario)
                    .FirstOrDefaultAsync();
            }

            return await ExisteEmailEnUsuariosAsync(email, idUsuarioExcluir);
        }

        public async Task<bool> ExisteEmailEnUsuariosAsync(string email, int idUsuarioExcluir = 0)
        {
            var emailUpper = NormalizarEmail(email).ToUpperInvariant();
            if (string.IsNullOrEmpty(emailUpper)) return false;

            return await _context.Usuarios
                .AsNoTracking()
                .AnyAsync(u =>
                    u.Id != idUsuarioExcluir &&
                    (u.NormalizedEmail == emailUpper ||
                     u.NormalizedUserName == emailUpper ||
                     (u.Email != null && u.Email.ToUpper() == emailUpper)));
        }

        public async Task<ServiceResult> ValidarDuplicadosAsync(
            string dni,
            string telefono,
            string email,
            int idPeluqueroExcluir = 0,
            int idUsuarioExcluir = 0)
        {
            if (await ExisteDniAsync(dni, idPeluqueroExcluir))
                return ServiceResult.Fail("Ya existe un peluquero registrado con el DNI ingresado.", "Dni");

            if (await ExisteTelefonoAsync(telefono, idPeluqueroExcluir))
                return ServiceResult.Fail("Ya existe un peluquero registrado con el número de teléfono ingresado.", "Telefono");

            if (await ExisteEmailEnUsuariosAsync(email, idUsuarioExcluir))
                return ServiceResult.Fail("Ya existe un usuario registrado con el correo electrónico ingresado.", "Email");

            return ServiceResult.Ok("Sin duplicados.");
        }

        private async Task<(ServiceResult? Error, List<int> ServiciosUnicos)> ValidarServiciosParaPeluqueroAsync(
            IEnumerable<int>? serviciosIdsRaw,
            HashSet<int>? yaAsociados = null)
        {
            var lista = (serviciosIdsRaw ?? Enumerable.Empty<int>()).ToList();
            if (lista.Count == 0)
                return (null, new List<int>());

            if (lista.Any(id => id <= 0))
                return (ServiceResult.Fail("Se incluyó un identificador de servicio inválido.", "ServiciosIds"), new());

            if (lista.Count != lista.Distinct().Count())
                return (ServiceResult.Fail("No se permiten asociaciones duplicadas de servicios.", "ServiciosIds"), new());

            var unicos = lista.ToList();
            var serviciosDb = await _context.Servicios
                .AsNoTracking()
                .Where(s => unicos.Contains(s.Id_servicio))
                .Select(s => new { s.Id_servicio, s.Nombre, s.Estado })
                .ToListAsync();

            if (serviciosDb.Count != unicos.Count)
                return (ServiceResult.Fail("Uno o más servicios seleccionados no existen.", "ServiciosIds"), new());

            foreach (var srv in serviciosDb)
            {
                var esNuevo = yaAsociados == null || !yaAsociados.Contains(srv.Id_servicio);
                if (esNuevo && srv.Estado != EstadosRegistro.Activo)
                    return (ServiceResult.Fail($"El servicio '{srv.Nombre}' no está activo y no puede asociarse.", "ServiciosIds"), new());
            }

            return (null, unicos);
        }

        private async Task<string?> ValidarTurnosAntesDeQuitarServiciosAsync(int idPeluquero, IReadOnlyCollection<int> serviciosAQuitar)
        {
            if (serviciosAQuitar.Count == 0)
                return null;

            var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var horaActualLocal = TimeOnly.FromDateTime(ahoraLocal);

            var conflicto = await _context.TurnoDetalles
                .AsNoTracking()
                .Where(td => td.Id_Peluquero == idPeluquero &&
                             serviciosAQuitar.Contains(td.Id_Servicio) &&
                             td.Turno != null &&
                             (td.Turno.Estado == EstadosTurno.Reservado ||
                              td.Turno.Estado == EstadosTurno.Confirmado ||
                              td.Turno.Estado == EstadosTurno.EnProceso) &&
                             (td.Turno.Fecha > hoyLocal ||
                              (td.Turno.Fecha == hoyLocal && td.Turno.Hora_Fin > horaActualLocal)))
                .Select(td => new { td.Id_Turno, ServicioNombre = td.Servicio!.Nombre })
                .FirstOrDefaultAsync();

            if (conflicto != null)
            {
                return $"No se puede quitar el servicio '{conflicto.ServicioNombre}' porque el peluquero tiene turnos futuros asignados (Turno #{conflicto.Id_Turno}).";
            }

            return null;
        }

        // ------------------------------------------------------------------
        // Alta interna atómica (Usuario + Rol Identity + Peluquero + Servicios + Agenda + Auditoría)
        // ------------------------------------------------------------------
        public async Task<ServiceResult<Peluquero>> CrearPeluqueroAsync(
            PeluqueroCrearDto dto,
            int? idUsuarioAdmin = null)
        {
            var validComunes = await ValidarCamposComunesAsync(
                dto.Nombre, dto.Apellido, dto.Dni, dto.Telefono, dto.Email,
                dto.Comision, dto.FechaContratacion, dto.FotoPerfil);
            if (!validComunes.Ok)
                return ServiceResult<Peluquero>.Fail(validComunes.Error!);

            var estadoNorm = NormalizarEstado(dto.Estado);
            if (estadoNorm == null)
                return ServiceResult<Peluquero>.Fail("El estado de cuenta indicado no es válido (valores permitidos: Activo o Inactivo).", "Estado");

            if (string.IsNullOrWhiteSpace(dto.Password))
                return ServiceResult<Peluquero>.Fail("La contraseña inicial es obligatoria.", "Password");

            if (!string.Equals(dto.Password, dto.ConfirmPassword, StringComparison.Ordinal))
                return ServiceResult<Peluquero>.Fail("La contraseña inicial y su confirmación no coinciden.", "ConfirmPassword");

            var validDup = await ValidarDuplicadosAsync(dto.Dni, dto.Telefono, dto.Email);
            if (!validDup.Succeeded)
                return ServiceResult<Peluquero>.Fail(validDup.Message, validDup.FieldErrors.Keys.FirstOrDefault());

            var validSrv = await ValidarServiciosParaPeluqueroAsync(dto.ServiciosIds);
            if (validSrv.Error != null)
                return ServiceResult<Peluquero>.Fail(validSrv.Error.Message);

            var validAgenda = await _agendaService.ValidarVigenciaAgendaAsync(
                0, dto.AgendaFechaDesde, dto.AgendaFechaHasta, dto.AgendaEstado, esNuevaAgenda: true);
            if (!validAgenda.Succeeded)
                return ServiceResult<Peluquero>.Fail(validAgenda.Message);

            var validHorarios = _agendaService.ValidarSolapamientosHorarios(dto.Horarios, exigirAlMenosUno: true);
            if (validHorarios.Error != null)
                return ServiceResult<Peluquero>.Fail(validHorarios.Error.Message);

            var validExcepciones = _agendaService.ValidarExcepcionesIniciales(
                dto.AgendaFechaDesde, dto.AgendaFechaHasta, dto.ExcepcionesIniciales);
            if (validExcepciones.Error != null)
                return ServiceResult<Peluquero>.Fail(validExcepciones.Error.Message);

            var emailNorm = NormalizarEmail(dto.Email);
            var dniNorm = NormalizarDni(dto.Dni);
            var telNorm = NormalizarTelefonoParaGuardar(dto.Telefono);
            var fotoNorm = ValidarFotoPerfilUrl(dto.FotoPerfil, out _);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var rolPeluquero = await _rolService.ObtenerOCrearAsync(NombresRol.Peluquero, "Peluqueros del salón");

                var usuario = new Usuario
                {
                    Nombre = NormalizarTexto(dto.Nombre),
                    Apellido = NormalizarTexto(dto.Apellido),
                    Dni = dniNorm,
                    Telefono = telNorm,
                    Email = emailNorm,
                    UserName = emailNorm,
                    EmailConfirmed = true,
                    Estado = estadoNorm,
                    FotoPerfil = fotoNorm,
                    IdRol = rolPeluquero.Id,
                    LockoutEnabled = true,
                    LockoutEnd = estadoNorm == EstadosRegistro.Inactivo ? DateTimeOffset.MaxValue : null
                };

                var createRes = await _userManager.CreateAsync(usuario, dto.Password);
                if (!createRes.Succeeded)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return ServiceResult<Peluquero>.Fail(string.Join(" ", createRes.Errors.Select(e => e.Description)));
                }

                var roleRes = await _userManager.AddToRoleAsync(usuario, rolPeluquero.Name!);
                if (!roleRes.Succeeded)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return ServiceResult<Peluquero>.Fail(string.Join(" ", roleRes.Errors.Select(e => e.Description)));
                }

                var peluquero = new Peluquero
                {
                    IdUsuario = usuario.Id,
                    FechaContratacion = dto.FechaContratacion,
                    Descripcion = TrimOrNull(dto.Descripcion),
                    Comision = Math.Round(dto.Comision, 2, MidpointRounding.AwayFromZero)
                };

                _context.Peluqueros.Add(peluquero);
                await _context.SaveChangesAsync();

                foreach (var idServicio in validSrv.ServiciosUnicos)
                {
                    _context.PeluqueroServicios.Add(new PeluqueroServicio
                    {
                        PeluqueroId = peluquero.Id,
                        ServicioId = idServicio
                    });
                }

                var agendaRes = await _agendaService.CrearAgendaEnTransaccionActualAsync(
                    peluquero.Id,
                    dto.AgendaFechaDesde,
                    dto.AgendaFechaHasta,
                    dto.AgendaEstado,
                    dto.Horarios,
                    dto.ExcepcionesIniciales);

                if (!agendaRes.Succeeded)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return ServiceResult<Peluquero>.Fail(agendaRes.Message);
                }

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Alta",
                    "Peluquero",
                    ResultadosAuditoria.Exito,
                    $"Alta interna de peluquero #{peluquero.Id} (Usuario #{usuario.Id}: {usuario.Nombre} {usuario.Apellido}, DNI: {dniNorm}, Estado: {usuario.Estado}, Servicios: {validSrv.ServiciosUnicos.Count}, Agenda #{agendaRes.Data!.IdAgenda}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                peluquero.Usuario = usuario;
                return ServiceResult<Peluquero>.Ok(peluquero, "Peluquero registrado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Peluquero>.Fail("No se pudo registrar el peluquero debido a un error interno. No se guardaron datos parciales.");
            }
        }

        // ------------------------------------------------------------------
        // Modificación administrativa y actualización de servicios
        // ------------------------------------------------------------------
        public async Task<ServiceResult<Peluquero>> ModificarPeluqueroAsync(
            PeluqueroEditarDto dto,
            int? idUsuarioAdmin = null)
        {
            var peluquero = await _context.Peluqueros
                .Include(p => p.Usuario)
                .Include(p => p.PeluqueroServicios)
                .FirstOrDefaultAsync(p => p.Id == dto.Id);

            if (peluquero?.Usuario == null)
                return ServiceResult<Peluquero>.Fail("El peluquero indicado no existe.");

            var validComunes = await ValidarCamposComunesAsync(
                dto.Nombre, dto.Apellido, dto.Dni, dto.Telefono, dto.Email,
                dto.Comision, dto.FechaContratacion, dto.FotoPerfil);
            if (!validComunes.Ok)
                return ServiceResult<Peluquero>.Fail(validComunes.Error!);

            var validDup = await ValidarDuplicadosAsync(
                dto.Dni, dto.Telefono, dto.Email,
                idPeluqueroExcluir: peluquero.Id,
                idUsuarioExcluir: peluquero.IdUsuario);
            if (!validDup.Succeeded)
                return ServiceResult<Peluquero>.Fail(validDup.Message, validDup.FieldErrors.Keys.FirstOrDefault());

            var existentesSrv = (peluquero.PeluqueroServicios ?? Enumerable.Empty<PeluqueroServicio>())
                .Select(ps => ps.ServicioId)
                .ToHashSet();

            var validSrv = await ValidarServiciosParaPeluqueroAsync(dto.ServiciosIds, existentesSrv);
            if (validSrv.Error != null)
                return ServiceResult<Peluquero>.Fail(validSrv.Error.Message);

            var nuevosSet = validSrv.ServiciosUnicos.ToHashSet();
            var aQuitar = existentesSrv.Where(id => !nuevosSet.Contains(id)).ToList();
            var conflictoTurnosSrv = await ValidarTurnosAntesDeQuitarServiciosAsync(peluquero.Id, aQuitar);
            if (conflictoTurnosSrv != null)
                return ServiceResult<Peluquero>.Fail(conflictoTurnosSrv);

            var emailNorm = NormalizarEmail(dto.Email);
            var dniNorm = NormalizarDni(dto.Dni);
            var telNorm = NormalizarTelefonoParaGuardar(dto.Telefono);
            var fotoNorm = ValidarFotoPerfilUrl(dto.FotoPerfil, out _);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var usuario = peluquero.Usuario;
                usuario.Nombre = NormalizarTexto(dto.Nombre);
                usuario.Apellido = NormalizarTexto(dto.Apellido);
                usuario.Dni = dniNorm;
                usuario.Telefono = telNorm;
                usuario.FotoPerfil = fotoNorm;

                if (!string.Equals(usuario.Email, emailNorm, StringComparison.OrdinalIgnoreCase))
                {
                    var emailRes = await _userManager.SetEmailAsync(usuario, emailNorm);
                    if (!emailRes.Succeeded)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<Peluquero>.Fail(string.Join(" ", emailRes.Errors.Select(e => e.Description)));
                    }

                    var userRes = await _userManager.SetUserNameAsync(usuario, emailNorm);
                    if (!userRes.Succeeded)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<Peluquero>.Fail(string.Join(" ", userRes.Errors.Select(e => e.Description)));
                    }
                }

                peluquero.FechaContratacion = dto.FechaContratacion;
                peluquero.Descripcion = TrimOrNull(dto.Descripcion);
                peluquero.Comision = Math.Round(dto.Comision, 2, MidpointRounding.AwayFromZero);

                if (aQuitar.Count > 0)
                {
                    var remover = peluquero.PeluqueroServicios!
                        .Where(ps => aQuitar.Contains(ps.ServicioId))
                        .ToList();
                    _context.PeluqueroServicios.RemoveRange(remover);
                }

                foreach (var idAgregar in validSrv.ServiciosUnicos.Where(id => !existentesSrv.Contains(id)))
                {
                    _context.PeluqueroServicios.Add(new PeluqueroServicio
                    {
                        PeluqueroId = peluquero.Id,
                        ServicioId = idAgregar
                    });
                }

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Modificacion",
                    "Peluquero",
                    ResultadosAuditoria.Exito,
                    $"Modificación administrativa de peluquero #{peluquero.Id} ({usuario.Nombre} {usuario.Apellido}, Comisión: {peluquero.Comision:N2}%, Servicios: {validSrv.ServiciosUnicos.Count}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult<Peluquero>.Ok(peluquero, "Peluquero actualizado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Peluquero>.Fail("No se pudo actualizar el peluquero.");
            }
        }

        public async Task<ServiceResult> ActualizarServiciosPeluqueroAsync(
            int idPeluquero,
            List<int>? serviciosIds,
            int? idUsuarioAdmin = null)
        {
            var peluquero = await _context.Peluqueros
                .Include(p => p.PeluqueroServicios)
                .FirstOrDefaultAsync(p => p.Id == idPeluquero);

            if (peluquero == null)
                return ServiceResult.Fail("El peluquero indicado no existe.");

            var existentes = (peluquero.PeluqueroServicios ?? Enumerable.Empty<PeluqueroServicio>())
                .Select(ps => ps.ServicioId)
                .ToHashSet();

            var validSrv = await ValidarServiciosParaPeluqueroAsync(serviciosIds, existentes);
            if (validSrv.Error != null)
                return validSrv.Error;

            var nuevosSet = validSrv.ServiciosUnicos.ToHashSet();
            var aQuitar = existentes.Where(id => !nuevosSet.Contains(id)).ToList();
            var conflictoTurnos = await ValidarTurnosAntesDeQuitarServiciosAsync(idPeluquero, aQuitar);
            if (conflictoTurnos != null)
                return ServiceResult.Fail(conflictoTurnos);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                if (aQuitar.Count > 0)
                {
                    var remover = peluquero.PeluqueroServicios!
                        .Where(ps => aQuitar.Contains(ps.ServicioId))
                        .ToList();
                    _context.PeluqueroServicios.RemoveRange(remover);
                }

                foreach (var idAgregar in validSrv.ServiciosUnicos.Where(id => !existentes.Contains(id)))
                {
                    _context.PeluqueroServicios.Add(new PeluqueroServicio
                    {
                        PeluqueroId = peluquero.Id,
                        ServicioId = idAgregar
                    });
                }

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Modificacion",
                    "PeluqueroServicio",
                    ResultadosAuditoria.Exito,
                    $"Actualización de servicios del peluquero #{idPeluquero}: total {validSrv.ServiciosUnicos.Count} servicio(s).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("Servicios del peluquero actualizados correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudieron actualizar los servicios del peluquero.");
            }
        }

        // ------------------------------------------------------------------
        // Baja lógica y restablecimiento
        // ------------------------------------------------------------------
        public async Task<ServiceResult> DarDeBajaPeluqueroAsync(int idPeluquero, int? idUsuarioAdmin = null)
        {
            if (idPeluquero <= 0)
                return ServiceResult.Fail("Identificador de peluquero inválido.");

            var peluquero = await _context.Peluqueros
                .Include(p => p.Usuario)
                .FirstOrDefaultAsync(p => p.Id == idPeluquero);

            if (peluquero?.Usuario == null)
                return ServiceResult.Fail("El peluquero indicado no existe.");

            var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var horaActualLocal = TimeOnly.FromDateTime(ahoraLocal);

            var tieneTurnosPendientes = await _context.TurnoDetalles
                .AsNoTracking()
                .AnyAsync(td => td.Id_Peluquero == idPeluquero &&
                                td.Turno != null &&
                                (td.Turno.Estado == EstadosTurno.Reservado ||
                                 td.Turno.Estado == EstadosTurno.Confirmado ||
                                 td.Turno.Estado == EstadosTurno.EnProceso) &&
                                (td.Turno.Fecha > hoyLocal ||
                                 (td.Turno.Fecha == hoyLocal && td.Turno.Hora_Fin > horaActualLocal)));

            if (tieneTurnosPendientes)
            {
                return ServiceResult.Fail(
                    "No se puede dar de baja al peluquero porque tiene turnos futuros designados. Por favor, reasigne o cancele esos turnos primero.");
            }

            if (peluquero.Usuario.Estado == EstadosRegistro.Inactivo)
                return ServiceResult.Ok("El peluquero ya se encontraba inactivo.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var usuario = peluquero.Usuario;
                usuario.Estado = EstadosRegistro.Inactivo;
                usuario.LockoutEnabled = true;
                usuario.LockoutEnd = DateTimeOffset.MaxValue;
                await _userManager.UpdateSecurityStampAsync(usuario);

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Baja",
                    "Peluquero",
                    ResultadosAuditoria.Exito,
                    $"Baja lógica de peluquero #{peluquero.Id} (Usuario #{usuario.Id}: {usuario.Nombre} {usuario.Apellido}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("El peluquero ha sido dado de baja correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo dar de baja al peluquero.");
            }
        }

        public async Task<ServiceResult> RestablecerPeluqueroAsync(int idPeluquero, int? idUsuarioAdmin = null)
        {
            if (idPeluquero <= 0)
                return ServiceResult.Fail("Identificador de peluquero inválido.");

            var peluquero = await _context.Peluqueros
                .Include(p => p.Usuario)
                .FirstOrDefaultAsync(p => p.Id == idPeluquero);

            if (peluquero?.Usuario == null)
                return ServiceResult.Fail("El peluquero indicado no existe.");

            var usuario = peluquero.Usuario;
            if (!string.IsNullOrWhiteSpace(usuario.Dni) && await ExisteDniAsync(usuario.Dni, peluquero.Id))
                return ServiceResult.Fail("No es posible restablecer la cuenta porque existe otro peluquero con el mismo DNI.");

            if (!string.IsNullOrWhiteSpace(usuario.Telefono) && await ExisteTelefonoAsync(usuario.Telefono, peluquero.Id))
                return ServiceResult.Fail("No es posible restablecer la cuenta porque existe otro peluquero con el mismo teléfono.");

            if (!string.IsNullOrWhiteSpace(usuario.Email) && await ExisteEmailEnUsuariosAsync(usuario.Email, usuario.Id))
                return ServiceResult.Fail("No es posible restablecer la cuenta porque existe otro usuario con el mismo correo electrónico.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var rolPeluquero = await _rolService.ObtenerOCrearAsync(NombresRol.Peluquero, "Peluqueros del salón");
                usuario.IdRol = rolPeluquero.Id;
                if (!await _userManager.IsInRoleAsync(usuario, rolPeluquero.Name!))
                    await _userManager.AddToRoleAsync(usuario, rolPeluquero.Name!);

                usuario.Estado = EstadosRegistro.Activo;
                usuario.LockoutEnd = null;
                usuario.AccessFailedCount = 0;
                await _userManager.UpdateSecurityStampAsync(usuario);

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Restablecimiento",
                    "Peluquero",
                    ResultadosAuditoria.Exito,
                    $"Restablecimiento de cuenta de peluquero #{peluquero.Id} (Usuario #{usuario.Id}: {usuario.Nombre} {usuario.Apellido}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("Cuenta de peluquero restablecida correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo restablecer la cuenta del peluquero.");
            }
        }

        // ------------------------------------------------------------------
        // Perfil propio del peluquero autenticado
        // ------------------------------------------------------------------
        public async Task<PeluqueroMiPerfilVm?> ObtenerMiPerfilAsync(int idUsuarioAutenticado)
        {
            if (idUsuarioAutenticado <= 0)
                return null;

            var pel = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Include(p => p.PeluqueroServicios!)
                    .ThenInclude(ps => ps.Servicio)
                .FirstOrDefaultAsync(p => p.IdUsuario == idUsuarioAutenticado);

            if (pel?.Usuario == null)
                return null;

            var detalle = await MapearDetalleAsync(pel);
            if (detalle == null)
                return null;

            return new PeluqueroMiPerfilVm
            {
                IdPeluquero = detalle.IdPeluquero,
                IdUsuario = detalle.IdUsuario,
                Estado = detalle.Estado,
                Dni = detalle.Dni,
                FechaContratacion = detalle.FechaContratacion,
                Descripcion = detalle.Descripcion,
                Comision = detalle.Comision,
                DatosPersonales = new PeluqueroPerfilEditarDto
                {
                    Nombre = detalle.Nombre,
                    Apellido = detalle.Apellido,
                    Telefono = detalle.Telefono ?? string.Empty,
                    Email = detalle.Email ?? string.Empty,
                    FotoPerfil = detalle.FotoPerfil
                },
                Servicios = detalle.Servicios,
                Agendas = detalle.Agendas
            };
        }

        public async Task<ServiceResult<Usuario>> ModificarMiPerfilAsync(
            int idUsuarioAutenticado,
            PeluqueroPerfilEditarDto dto)
        {
            if (idUsuarioAutenticado <= 0)
                return ServiceResult<Usuario>.Fail("Sesión de usuario inválida.");

            var peluquero = await _context.Peluqueros
                .Include(p => p.Usuario)
                    .ThenInclude(u => u!.Rol)
                .FirstOrDefaultAsync(p => p.IdUsuario == idUsuarioAutenticado);

            if (peluquero?.Usuario == null)
                return ServiceResult<Usuario>.Fail("No se encontró un perfil de peluquero asociado a su cuenta.");

            if (peluquero.Usuario.Estado != EstadosRegistro.Activo ||
                !string.Equals(peluquero.Usuario.Rol?.Name, NombresRol.Peluquero, StringComparison.OrdinalIgnoreCase))
            {
                return ServiceResult<Usuario>.Fail("Su cuenta no se encuentra habilitada para modificar su perfil.");
            }

            var nombre = NormalizarTexto(dto.Nombre);
            var apellido = NormalizarTexto(dto.Apellido);
            var telefono = NormalizarTelefonoParaGuardar(dto.Telefono);
            var telDigitos = SoloDigitos(telefono);
            var email = NormalizarEmail(dto.Email);
            var fotoNorm = ValidarFotoPerfilUrl(dto.FotoPerfil, out var fotoErr);

            if (string.IsNullOrEmpty(nombre) || nombre.Length > 100)
                return ServiceResult<Usuario>.Fail("El nombre es obligatorio y no debe superar los 100 caracteres.", "Nombre");

            if (string.IsNullOrEmpty(apellido) || apellido.Length > 100)
                return ServiceResult<Usuario>.Fail("El apellido es obligatorio y no debe superar los 100 caracteres.", "Apellido");

            if (string.IsNullOrEmpty(telefono) || telefono.Length > 30 || telDigitos.Length < 6 || !Regex.IsMatch(telefono, @"^[\d\s\+\-\(\)]+$"))
                return ServiceResult<Usuario>.Fail("El teléfono ingresado no tiene un formato válido.", "Telefono");

            if (!EsEmailValido(email) || email.Length > 254)
                return ServiceResult<Usuario>.Fail("El correo electrónico ingresado no es válido.", "Email");

            if (fotoErr != null)
                return ServiceResult<Usuario>.Fail(fotoErr, "FotoPerfil");

            if (await ExisteTelefonoAsync(telefono, peluquero.Id))
                return ServiceResult<Usuario>.Fail("Ya existe otro peluquero registrado con el teléfono ingresado.", "Telefono");

            if (await ExisteEmailEnUsuariosAsync(email, peluquero.IdUsuario))
                return ServiceResult<Usuario>.Fail("Ya existe otro usuario registrado con el correo electrónico ingresado.", "Email");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var usuario = peluquero.Usuario;
                usuario.Nombre = nombre;
                usuario.Apellido = apellido;
                usuario.Telefono = telefono;
                if (dto.FotoPerfil != null)
                    usuario.FotoPerfil = fotoNorm;

                if (!string.Equals(usuario.Email, email, StringComparison.OrdinalIgnoreCase))
                {
                    var emailRes = await _userManager.SetEmailAsync(usuario, email);
                    if (!emailRes.Succeeded)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<Usuario>.Fail(string.Join(" ", emailRes.Errors.Select(e => e.Description)));
                    }

                    var userRes = await _userManager.SetUserNameAsync(usuario, email);
                    if (!userRes.Succeeded)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<Usuario>.Fail(string.Join(" ", userRes.Errors.Select(e => e.Description)));
                    }
                }

                _auditoriaService.AgregarSinGuardar(
                    usuario.Id,
                    "ModificacionPerfil",
                    "Peluquero",
                    ResultadosAuditoria.Exito,
                    $"El peluquero #{peluquero.Id} actualizó sus datos personales (Usuario #{usuario.Id}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult<Usuario>.Ok(usuario, "Tus datos personales han sido actualizados correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Usuario>.Fail("No se pudieron guardar los cambios en tu perfil.");
            }
        }

        // ------------------------------------------------------------------
        // Consultas en solo lectura para futura Gestión de Turnos (Sección 13)
        // ------------------------------------------------------------------
        public async Task<List<PeluqueroDisponibleResumenVm>> ObtenerPeluquerosPorServicioAsync(
            int idServicio,
            bool soloConAgendaVigente = false,
            DateOnly? fechaReferencia = null)
        {
            if (idServicio <= 0)
                return new List<PeluqueroDisponibleResumenVm>();

            var fecha = fechaReferencia ?? DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            var candidatos = await _context.PeluqueroServicios
                .AsNoTracking()
                .Where(ps => ps.ServicioId == idServicio &&
                             ps.Servicio != null &&
                             ps.Servicio.Estado == EstadosRegistro.Activo &&
                             ps.Peluquero != null &&
                             ps.Peluquero.Usuario != null &&
                             ps.Peluquero.Usuario.Estado == EstadosRegistro.Activo)
                .Select(ps => new
                {
                    ps.Peluquero!.Id,
                    ps.Peluquero.IdUsuario,
                    NombreCompleto = ps.Peluquero.Usuario!.Nombre + " " + ps.Peluquero.Usuario.Apellido,
                    ps.Peluquero.Usuario.FotoPerfil,
                    TieneAgendaVigente = ps.Peluquero.Agendas!.Any(a =>
                        a.Estado == EstadosRegistro.Activo &&
                        a.FechaDesde <= fecha &&
                        (a.FechaHasta == null || a.FechaHasta >= fecha) &&
                        a.HorariosSemanales!.Any())
                })
                .OrderBy(x => x.NombreCompleto)
                .ToListAsync();

            if (soloConAgendaVigente)
                candidatos = candidatos.Where(x => x.TieneAgendaVigente).ToList();

            return candidatos.Select(c => new PeluqueroDisponibleResumenVm
            {
                IdPeluquero = c.Id,
                IdUsuario = c.IdUsuario,
                NombreCompleto = c.NombreCompleto.Trim(),
                FotoPerfil = c.FotoPerfil,
                TieneAgendaVigente = c.TieneAgendaVigente
            }).ToList();
        }

        public async Task<ResultadoDisponibilidadAgendaVm> VerificarDisponibilidadParaServicioAsync(
            int idPeluquero,
            int idServicio,
            DateOnly fecha,
            TimeOnly horaInicio,
            int? idTurnoExcluir = null)
        {
            if (idPeluquero <= 0 || idServicio <= 0 || fecha == default)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    MotivoNoDisponible = "Los parámetros para evaluar la disponibilidad no son válidos."
                };
            }

            var servicio = await _context.Servicios
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id_servicio == idServicio);

            if (servicio == null || servicio.Estado != EstadosRegistro.Activo)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    MotivoNoDisponible = "El servicio solicitado no existe o no se encuentra activo."
                };
            }

            if (servicio.Duracion <= 0)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    MotivoNoDisponible = "La duración configurada del servicio no es válida."
                };
            }

            var inicioTs = horaInicio.ToTimeSpan();
            var finTs = inicioTs.Add(TimeSpan.FromMinutes(servicio.Duracion));
            if (finTs >= TimeSpan.FromDays(1))
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    HoraInicioEvaluada = horaInicio,
                    MotivoNoDisponible = "La duración del servicio excede el límite horario del día."
                };
            }

            var horaFin = TimeOnly.FromTimeSpan(finTs);

            var habilitado = await _context.PeluqueroServicios
                .AsNoTracking()
                .AnyAsync(ps => ps.PeluqueroId == idPeluquero && ps.ServicioId == idServicio);

            if (!habilitado)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    HoraInicioEvaluada = horaInicio,
                    HoraFinEvaluada = horaFin,
                    MotivoNoDisponible = "El peluquero no está habilitado para prestar el servicio solicitado."
                };
            }

            return await _agendaService.VerificarDisponibilidadEfectivaAsync(
                idPeluquero,
                fecha,
                horaInicio,
                horaFin,
                idTurnoExcluir);
        }

        public async Task<List<PeluqueroDisponibleResumenVm>> ObtenerPeluquerosHabilitadosParaServicioYHorarioAsync(
            int idServicio,
            DateOnly fecha,
            TimeOnly horaInicio,
            TimeOnly horaFin,
            int? idTurnoExcluir = null)
        {
            var habilitados = await ObtenerPeluquerosPorServicioAsync(idServicio, soloConAgendaVigente: true, fechaReferencia: fecha);
            var resultado = new List<PeluqueroDisponibleResumenVm>();

            foreach (var pel in habilitados)
            {
                var disp = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                    pel.IdPeluquero,
                    fecha,
                    horaInicio,
                    horaFin,
                    idTurnoExcluir);
                if (disp.EstaDisponible)
                    resultado.Add(pel);
            }

            return resultado;
        }

        public async Task<List<PeluqueroDisponibleResumenVm>> ObtenerPeluquerosDisponiblesParaServicioAsync(
            int idServicio,
            DateOnly fecha,
            TimeOnly horaInicio,
            int? idTurnoExcluir = null)
        {
            if (idServicio <= 0 || fecha == default)
                return new List<PeluqueroDisponibleResumenVm>();

            var servicio = await _context.Servicios
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id_servicio == idServicio && s.Estado == EstadosRegistro.Activo);

            if (servicio == null || servicio.Duracion <= 0)
                return new List<PeluqueroDisponibleResumenVm>();

            var finTs = horaInicio.ToTimeSpan().Add(TimeSpan.FromMinutes(servicio.Duracion));
            if (finTs >= TimeSpan.FromDays(1))
                return new List<PeluqueroDisponibleResumenVm>();

            var horaFin = TimeOnly.FromTimeSpan(finTs);
            return await ObtenerPeluquerosHabilitadosParaServicioYHorarioAsync(
                idServicio,
                fecha,
                horaInicio,
                horaFin,
                idTurnoExcluir);
        }
    }
}

using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.Options;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HairApp.Services
{
    public class RegistroClienteDto
    {
        public string Nombre { get; set; } = string.Empty;
        public string Apellido { get; set; } = string.Empty;
        public string Dni { get; set; } = string.Empty;
        public string Telefono { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public DateOnly FechaNacimiento { get; set; }
        public string Password { get; set; } = string.Empty;
        public string ConfirmPassword { get; set; } = string.Empty;
    }

    public class RegistroClienteResultadoVm
    {
        public bool Succeeded { get; set; }
        public string Message { get; set; } = string.Empty;
        public string? CampoError { get; set; }
        public int? IdUsuario { get; set; }
        public int? IdCliente { get; set; }
        public string? EmailNormalizado { get; set; }
        public bool CorreoConfirmacionEnviado { get; set; }
        public bool SmtpConfigurado { get; set; }
        public string? DetalleCorreo { get; set; }
    }

    public class RestablecimientoTokenData
    {
        public int UserId { get; set; }
        public string SecurityStamp { get; set; } = string.Empty;
        public DateTime ExpiresAtUtc { get; set; }
    }

    /// <summary>
    /// Gestiona el ciclo de vida público e interno de la cuenta del cliente:
    /// registro transaccional (Usuario + Cliente + UsuarioRoles + Auditoría),
    /// confirmación/reenvío de correo, recuperación de contraseña, baja voluntaria y restablecimiento.
    /// </summary>
    public class AutogestionCuentaService
    {
        private const string RestablecimientoPurpose = "HairApp.Autogestion.RestablecimientoCuenta.v1";

        private readonly ApplicationDbContext _context;
        private readonly UserManager<Usuario> _userManager;
        private readonly RolService _rolService;
        private readonly CuentaClienteAuditoriaService _cuentaAuditoria;
        private readonly IEmailDeliveryService _emailDelivery;
        private readonly IDataProtector _protector;
        private readonly AutogestionClientesOptions _options;

        public AutogestionCuentaService(
            ApplicationDbContext context,
            UserManager<Usuario> userManager,
            RolService rolService,
            CuentaClienteAuditoriaService cuentaAuditoria,
            IEmailDeliveryService emailDelivery,
            IDataProtectionProvider dataProtectionProvider,
            IOptions<AutogestionClientesOptions> options)
        {
            _context = context;
            _userManager = userManager;
            _rolService = rolService;
            _cuentaAuditoria = cuentaAuditoria;
            _emailDelivery = emailDelivery;
            _protector = dataProtectionProvider.CreateProtector(RestablecimientoPurpose);
            _options = options.Value ?? new AutogestionClientesOptions();
        }

        private static long BuildLockKey(byte namespacePrefix, string value)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value));
            var hash32 = BitConverter.ToUInt32(bytes, 0);
            return ((long)namespacePrefix << 56) | hash32;
        }

        private async Task AdquirirLockAdvisoryAsync(long key)
        {
            if (_context.Database.IsNpgsql())
            {
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})");
            }
        }

        private static string NormalizarTexto(string? s) =>
            string.IsNullOrWhiteSpace(s) ? string.Empty : Regex.Replace(s.Trim(), @"\s+", " ");

        public async Task<RegistroClienteResultadoVm> RegistrarClienteWebAsync(
            RegistroClienteDto dto,
            Func<int, string, string>? buildConfirmUrl)
        {
            if (dto == null)
                return new RegistroClienteResultadoVm { Succeeded = false, Message = "Los datos de registro son obligatorios." };

            var nombre = NormalizarTexto(dto.Nombre);
            var apellido = NormalizarTexto(dto.Apellido);
            var dniNorm = ClienteService.NormalizarDni(dto.Dni);
            var telNorm = NormalizarTexto(dto.Telefono);
            var emailNorm = ClienteService.NormalizarEmail(dto.Email);
            var hoyLocal = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            if (string.IsNullOrEmpty(nombre) || nombre.Length > 100)
                return new RegistroClienteResultadoVm { Succeeded = false, CampoError = nameof(dto.Nombre), Message = "Ingresá un nombre válido (máximo 100 caracteres)." };

            if (string.IsNullOrEmpty(apellido) || apellido.Length > 100)
                return new RegistroClienteResultadoVm { Succeeded = false, CampoError = nameof(dto.Apellido), Message = "Ingresá un apellido válido (máximo 100 caracteres)." };

            if (string.IsNullOrEmpty(dniNorm) || dniNorm.Length < 6 || dniNorm.Length > 20 || !Regex.IsMatch(dniNorm, @"^[A-Z0-9]+$"))
                return new RegistroClienteResultadoVm { Succeeded = false, CampoError = nameof(dto.Dni), Message = "Ingresá un DNI válido (entre 6 y 20 caracteres alfanuméricos)." };

            var soloDigitosTel = ClienteService.SoloDigitos(telNorm);
            if (string.IsNullOrEmpty(telNorm) || telNorm.Length > 30 || soloDigitosTel.Length < 6)
                return new RegistroClienteResultadoVm { Succeeded = false, CampoError = nameof(dto.Telefono), Message = "Ingresá un número de teléfono válido (al menos 6 dígitos)." };

            if (string.IsNullOrEmpty(emailNorm) || emailNorm.Length > 256 || !new EmailAddressAttribute().IsValid(emailNorm))
                return new RegistroClienteResultadoVm { Succeeded = false, CampoError = nameof(dto.Email), Message = "Ingresá un correo electrónico válido." };

            if (dto.FechaNacimiento == default || dto.FechaNacimiento > hoyLocal || dto.FechaNacimiento < new DateOnly(1900, 1, 1))
                return new RegistroClienteResultadoVm { Succeeded = false, CampoError = nameof(dto.FechaNacimiento), Message = "La fecha de nacimiento es obligatoria y no puede ser futura ni anterior a 1900." };

            if (string.IsNullOrEmpty(dto.Password) || !string.Equals(dto.Password, dto.ConfirmPassword, StringComparison.Ordinal))
                return new RegistroClienteResultadoVm { Succeeded = false, CampoError = nameof(dto.ConfirmPassword), Message = "La contraseña y su confirmación no coinciden." };

            var emailUpper = emailNorm.ToUpperInvariant();
            Usuario usuarioCreado;
            Cliente clienteCreado;

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var k1 = BuildLockKey(6, dniNorm);
                var k2 = BuildLockKey(7, emailUpper);
                foreach (var key in new[] { k1, k2 }.Distinct().OrderBy(x => x))
                {
                    await AdquirirLockAdvisoryAsync(key);
                }

                // Verificar email único en Usuarios
                var dupEmail = await _context.Usuarios
                    .AsNoTracking()
                    .AnyAsync(u => u.NormalizedEmail == emailUpper || u.NormalizedUserName == emailUpper);
                if (dupEmail)
                {
                    await tx.RollbackAsync();
                    return new RegistroClienteResultadoVm
                    {
                        Succeeded = false,
                        CampoError = nameof(dto.Email),
                        Message = "Ya existe una cuenta registrada con el correo electrónico ingresado."
                    };
                }

                // Verificar DNI único en Usuarios (diferenciar perfil presencial existente sin vinculación automática insegura)
                var usuariosConDni = await _context.Usuarios
                    .AsNoTracking()
                    .Where(u => u.Dni != null && u.Dni != "")
                    .Select(u => new { u.Id, u.Dni, TienePassword = u.PasswordHash != null && u.PasswordHash != "" })
                    .ToListAsync();

                var coincidenciaDni = usuariosConDni
                    .FirstOrDefault(u => string.Equals(ClienteService.NormalizarDni(u.Dni), dniNorm, StringComparison.OrdinalIgnoreCase));

                if (coincidenciaDni != null)
                {
                    await tx.RollbackAsync();
                    if (!coincidenciaDni.TienePassword)
                    {
                        var esPresencial = await _context.Clientes.AsNoTracking().AnyAsync(c => c.IdUsuario == coincidenciaDni.Id);
                        if (esPresencial)
                        {
                            return new RegistroClienteResultadoVm
                            {
                                Succeeded = false,
                                CampoError = nameof(dto.Dni),
                                Message = "El DNI ingresado corresponde a un cliente registrado presencialmente en el salón. Para vincular tu cuenta web conservando tu historial, solicitalo personalmente en administración."
                            };
                        }
                    }

                    return new RegistroClienteResultadoVm
                    {
                        Succeeded = false,
                        CampoError = nameof(dto.Dni),
                        Message = "El DNI ingresado ya se encuentra registrado en el sistema."
                    };
                }

                var rolCliente = await _rolService.ObtenerOCrearAsync(NombresRol.Cliente, "Clientes del salón");

                usuarioCreado = new Usuario
                {
                    Nombre = nombre,
                    Apellido = apellido,
                    Dni = dniNorm,
                    Telefono = telNorm,
                    Email = emailNorm,
                    UserName = emailNorm,
                    IdRol = rolCliente.Id,
                    Estado = EstadosRegistro.Activo,
                    EmailConfirmed = false,
                    LockoutEnabled = true
                };

                var createRes = await _userManager.CreateAsync(usuarioCreado, dto.Password);
                if (!createRes.Succeeded)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return new RegistroClienteResultadoVm
                    {
                        Succeeded = false,
                        CampoError = nameof(dto.Password),
                        Message = string.Join(" ", createRes.Errors.Select(e => e.Description))
                    };
                }

                var addRoleRes = await _userManager.AddToRoleAsync(usuarioCreado, NombresRol.Cliente);
                if (!addRoleRes.Succeeded)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return new RegistroClienteResultadoVm
                    {
                        Succeeded = false,
                        Message = "No se pudo asignar el rol de cliente a la cuenta."
                    };
                }

                clienteCreado = new Cliente
                {
                    IdUsuario = usuarioCreado.Id,
                    FechaNacimiento = dto.FechaNacimiento
                };
                _context.Clientes.Add(clienteCreado);
                await _context.SaveChangesAsync();

                _cuentaAuditoria.AgregarEventoSinGuardar(
                    usuarioCreado.Id,
                    AccionesAuditoriaCuenta.AltaClienteUsuario,
                    new EventoCicloVidaCuentaPayload
                    {
                        IdUsuarioAfectado = usuarioCreado.Id,
                        IdClienteAfectado = clienteCreado.Id,
                        EstadoAnterior = null,
                        EstadoNuevo = EstadosRegistro.Activo,
                        Motivo = "Autorregistro web de cliente pendiente de confirmación de correo",
                        Origen = "Autogestion"
                    });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return new RegistroClienteResultadoVm
                {
                    Succeeded = false,
                    Message = "Ocurrió un error al registrar la cuenta. No se guardaron datos parciales; verificá la información e intentá nuevamente."
                };
            }

            // Generación y envío del enlace de confirmación fuera de la transacción ya confirmada
            var token = await _userManager.GenerateEmailConfirmationTokenAsync(usuarioCreado);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var callbackUrl = buildConfirmUrl != null ? buildConfirmUrl(usuarioCreado.Id, encodedToken) : string.Empty;

            EmailSendResult emailRes;
            if (!string.IsNullOrWhiteSpace(callbackUrl))
            {
                emailRes = await _emailDelivery.EnviarAsync(
                    emailNorm,
                    "Confirmá tu cuenta en HairApp",
                    $"<p>Hola {HtmlEncoder.Default.Encode(nombre)},</p>" +
                    $"<p>Gracias por registrarte en HairApp. Confirmá tu correo electrónico haciendo clic en el siguiente enlace:</p>" +
                    $"<p><a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>Confirmar mi cuenta</a></p>" +
                    $"<p>Si no solicitaste este registro, podés ignorar este mensaje.</p>");
            }
            else
            {
                emailRes = new EmailSendResult(false, _emailDelivery.EstaConfigurado, "No se pudo construir la URL de confirmación.");
            }

            return new RegistroClienteResultadoVm
            {
                Succeeded = true,
                IdUsuario = usuarioCreado.Id,
                IdCliente = clienteCreado.Id,
                EmailNormalizado = emailNorm,
                CorreoConfirmacionEnviado = emailRes.Enviado,
                SmtpConfigurado = emailRes.Configurado,
                DetalleCorreo = emailRes.MensajeError,
                Message = emailRes.Enviado
                    ? "Tu cuenta fue creada. Revisá tu correo electrónico para confirmar tu dirección antes de iniciar sesión."
                    : "Tu cuenta fue creada correctamente, pero el envío automático del correo de confirmación no está operativo en este momento."
            };
        }

        public async Task<ServiceResult> ConfirmarCorreoAsync(int userId, string encodedCode)
        {
            if (userId <= 0 || string.IsNullOrWhiteSpace(encodedCode))
                return ServiceResult.Fail("El enlace de confirmación no es válido.");

            var usuario = await _userManager.FindByIdAsync(userId.ToString());
            if (usuario == null)
                return ServiceResult.Fail("El enlace de confirmación no es válido o expiró.");

            if (usuario.EmailConfirmed)
                return ServiceResult.Ok("Tu correo electrónico ya estaba confirmado. Podés iniciar sesión.");

            string decoded;
            try
            {
                decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encodedCode));
            }
            catch (FormatException)
            {
                return ServiceResult.Fail("El token de confirmación está dañado o no es válido.");
            }

            var res = await _userManager.ConfirmEmailAsync(usuario, decoded);
            if (!res.Succeeded)
            {
                return ServiceResult.Fail("El enlace de confirmación es inválido o ya expiró. Solicitá un nuevo enlace.");
            }

            return ServiceResult.Ok("¡Correo confirmado! Ya podés iniciar sesión en HairApp.");
        }

        public async Task<EmailSendResult> ReenviarConfirmacionCorreoAsync(
            string email,
            Func<int, string, string> buildConfirmUrl)
        {
            var emailNorm = ClienteService.NormalizarEmail(email);
            if (string.IsNullOrEmpty(emailNorm))
                return new EmailSendResult(false, _emailDelivery.EstaConfigurado, "Correo inválido.");

            if (!_emailDelivery.EstaConfigurado)
            {
                return new EmailSendResult(false, false, "El servicio SMTP no se encuentra configurado en el servidor.");
            }

            var emailUpper = emailNorm.ToUpperInvariant();
            var usuario = await _context.Usuarios
                .Include(u => u.Rol)
                .FirstOrDefaultAsync(u => u.NormalizedEmail == emailUpper || u.NormalizedUserName == emailUpper);

            // Sin enumeración: solo envía si corresponde a un usuario web activo pendiente de confirmación
            if (usuario == null ||
                usuario.EmailConfirmed ||
                string.IsNullOrWhiteSpace(usuario.PasswordHash) ||
                !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
            {
                return new EmailSendResult(true, true, null);
            }

            var token = await _userManager.GenerateEmailConfirmationTokenAsync(usuario);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var callbackUrl = buildConfirmUrl(usuario.Id, encodedToken);

            return await _emailDelivery.EnviarAsync(
                usuario.Email!,
                "Reenvío de confirmación de correo - HairApp",
                $"<p>Hola {HtmlEncoder.Default.Encode(usuario.Nombre)},</p>" +
                $"<p>Confirmá tu correo electrónico en HairApp haciendo clic aquí:</p>" +
                $"<p><a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>Confirmar mi correo</a></p>");
        }

        public async Task<EmailSendResult> SolicitarRecuperacionContrasenaAsync(
            string email,
            Func<string, string> buildResetUrl)
        {
            var emailNorm = ClienteService.NormalizarEmail(email);
            if (string.IsNullOrEmpty(emailNorm))
                return new EmailSendResult(false, _emailDelivery.EstaConfigurado, "Correo inválido.");

            if (!_emailDelivery.EstaConfigurado)
            {
                return new EmailSendResult(false, false, "El servicio SMTP no se encuentra configurado para enviar enlaces de recuperación.");
            }

            var emailUpper = emailNorm.ToUpperInvariant();
            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u => u.NormalizedEmail == emailUpper || u.NormalizedUserName == emailUpper);

            // Nunca reactiva cuentas inactivas ni confirma correos ni revela inexistencia
            if (usuario == null ||
                !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase) ||
                !usuario.EmailConfirmed ||
                string.IsNullOrWhiteSpace(usuario.PasswordHash))
            {
                return new EmailSendResult(true, true, null);
            }

            var token = await _userManager.GeneratePasswordResetTokenAsync(usuario);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
            var callbackUrl = buildResetUrl(encodedToken);

            return await _emailDelivery.EnviarAsync(
                usuario.Email!,
                "Recuperación de contraseña - HairApp",
                $"<p>Hola {HtmlEncoder.Default.Encode(usuario.Nombre)},</p>" +
                $"<p>Recibimos una solicitud para restablecer tu contraseña. Hacé clic en el siguiente enlace:</p>" +
                $"<p><a href='{HtmlEncoder.Default.Encode(callbackUrl)}'>Restablecer contraseña</a></p>" +
                $"<p>Si no solicitaste este cambio, ignorá este correo.</p>");
        }

        public async Task<ServiceResult> RestablecerContrasenaPorTokenAsync(
            string email,
            string encodedCode,
            string nuevaPassword)
        {
            var emailNorm = ClienteService.NormalizarEmail(email);
            if (string.IsNullOrEmpty(emailNorm) || string.IsNullOrWhiteSpace(encodedCode) || string.IsNullOrWhiteSpace(nuevaPassword))
                return ServiceResult.Fail("Los datos para restablecer la contraseña no son válidos.");

            string decoded;
            try
            {
                decoded = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(encodedCode));
            }
            catch (FormatException)
            {
                return ServiceResult.Fail("El enlace de recuperación es inválido o está vencido.");
            }

            var emailUpper = emailNorm.ToUpperInvariant();
            var usuario = await _context.Usuarios
                .FirstOrDefaultAsync(u => u.NormalizedEmail == emailUpper || u.NormalizedUserName == emailUpper);

            if (usuario == null ||
                !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(usuario.PasswordHash))
            {
                return ServiceResult.Fail("No fue posible restablecer la contraseña. Verificá que el enlace sea válido y tu cuenta se encuentre activa.");
            }

            var res = await _userManager.ResetPasswordAsync(usuario, decoded, nuevaPassword);
            if (!res.Succeeded)
            {
                return ServiceResult.Fail(string.Join(" ", res.Errors.Select(e => e.Description)));
            }

            await _userManager.UpdateSecurityStampAsync(usuario);
            return ServiceResult.Ok("Tu contraseña ha sido restablecida correctamente.");
        }

        public async Task<ServiceResult> DarDeBajaVoluntariaAsync(
            int idUsuario,
            string passwordActual,
            string? motivo)
        {
            if (idUsuario <= 0 || string.IsNullOrWhiteSpace(passwordActual))
                return ServiceResult.Fail("Ingresá tu contraseña actual para confirmar la baja.");

            var usuarioPrev = await _userManager.FindByIdAsync(idUsuario.ToString());
            if (usuarioPrev == null || !string.Equals(usuarioPrev.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                return ServiceResult.Fail("La cuenta no se encuentra activa.");

            var passOk = await _userManager.CheckPasswordAsync(usuarioPrev, passwordActual);
            if (!passOk)
                return ServiceResult.Fail("La contraseña ingresada es incorrecta.", nameof(passwordActual));

            var idCliente = await _context.Clientes
                .AsNoTracking()
                .Where(c => c.IdUsuario == idUsuario)
                .Select(c => c.Id)
                .FirstOrDefaultAsync();

            if (idCliente <= 0)
                return ServiceResult.Fail("No existe un perfil de cliente asociado a esta cuenta.");

            var diasPlazo = _options.DiasRestablecimientoCuenta > 0 ? _options.DiasRestablecimientoCuenta : 30;
            var motivoLimpio = string.IsNullOrWhiteSpace(motivo) ? "Solicitud de baja voluntaria del cliente" : NormalizarTexto(motivo);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLockAdvisoryAsync((8L << 56) | (uint)idCliente);

                var cliente = await _context.Clientes
                    .Include(c => c.Usuario)
                    .FirstOrDefaultAsync(c => c.Id == idCliente && c.IdUsuario == idUsuario);

                if (cliente?.Usuario == null || !string.Equals(cliente.Usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return ServiceResult.Fail("La cuenta ya se encuentra inactiva.");
                }

                var tieneTurnosActivos = await _context.Turnos
                    .AsNoTracking()
                    .AnyAsync(t => t.IdCliente == idCliente && EstadosTurno.Activos.Contains(t.Estado));

                if (tieneTurnosActivos)
                {
                    await tx.RollbackAsync();
                    return ServiceResult.Fail("No podés dar de baja tu cuenta mientras tengas turnos activos (Reservado, Confirmado o En proceso). Cancelalos primero si deseás continuar.");
                }

                cliente.Usuario.Estado = EstadosRegistro.Inactivo;
                cliente.Usuario.SecurityStamp = Guid.NewGuid().ToString();
                cliente.Usuario.ConcurrencyStamp = Guid.NewGuid().ToString();

                _cuentaAuditoria.AgregarEventoSinGuardar(
                    idUsuario,
                    AccionesAuditoriaCuenta.BajaClienteVoluntaria,
                    new EventoCicloVidaCuentaPayload
                    {
                        IdUsuarioAfectado = idUsuario,
                        IdClienteAfectado = idCliente,
                        EstadoAnterior = EstadosRegistro.Activo,
                        EstadoNuevo = EstadosRegistro.Inactivo,
                        Motivo = motivoLimpio,
                        DiasRestablecimiento = diasPlazo,
                        Origen = "Autogestion"
                    });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult.Ok($"Tu cuenta fue dada de baja lógicamente. Conservarás tu historial y podrás restablecerla dentro de los próximos {diasPlazo} días.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo procesar la baja voluntaria de tu cuenta. No se realizaron cambios.");
            }
        }

        public string GenerarTokenRestablecimiento(int userId, string securityStamp)
        {
            var payload = new RestablecimientoTokenData
            {
                UserId = userId,
                SecurityStamp = securityStamp,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(10)
            };
            var json = JsonSerializer.Serialize(payload);
            var protectedBytes = _protector.Protect(Encoding.UTF8.GetBytes(json));
            return WebEncoders.Base64UrlEncode(protectedBytes);
        }

        public RestablecimientoTokenData? ValidarTokenRestablecimiento(string? token)
        {
            if (string.IsNullOrWhiteSpace(token))
                return null;

            try
            {
                var protectedBytes = WebEncoders.Base64UrlDecode(token);
                var plainBytes = _protector.Unprotect(protectedBytes);
                var data = JsonSerializer.Deserialize<RestablecimientoTokenData>(Encoding.UTF8.GetString(plainBytes));
                if (data == null || data.UserId <= 0 || data.ExpiresAtUtc < DateTime.UtcNow)
                    return null;
                return data;
            }
            catch
            {
                return null;
            }
        }

        public async Task<ServiceResult<Usuario>> EjecutarRestablecimientoVoluntarioAsync(
            string token,
            DateTime? ahoraUtcOverride = null)
        {
            var tokenData = ValidarTokenRestablecimiento(token);
            if (tokenData == null)
                return ServiceResult<Usuario>.Fail("La sesión temporal de restablecimiento expiró o no es válida. Volvé a iniciar sesión.");

            var idCliente = await _context.Clientes
                .AsNoTracking()
                .Where(c => c.IdUsuario == tokenData.UserId)
                .Select(c => c.Id)
                .FirstOrDefaultAsync();

            if (idCliente <= 0)
                return ServiceResult<Usuario>.Fail("No se encontró un perfil de cliente asociado a esta cuenta.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLockAdvisoryAsync((8L << 56) | (uint)idCliente);

                var cliente = await _context.Clientes
                    .Include(c => c.Usuario)
                        .ThenInclude(u => u!.Rol)
                    .FirstOrDefaultAsync(c => c.Id == idCliente && c.IdUsuario == tokenData.UserId);

                var u = cliente?.Usuario;
                if (u == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Usuario>.Fail("La cuenta indicada no existe.");
                }

                if (!string.Equals(u.SecurityStamp, tokenData.SecurityStamp, StringComparison.Ordinal))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Usuario>.Fail("El estado de la cuenta cambió desde tu solicitud. Iniciá sesión nuevamente.");
                }

                if (string.Equals(u.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Usuario>.Fail("La cuenta ya se encuentra activa.");
                }

                var elig = await _cuentaAuditoria.EvaluarElegibilidadRestablecimientoAsync(u.Id, idCliente, ahoraUtcOverride);
                if (!elig.Elegible)
                {
                    _cuentaAuditoria.AgregarEventoSinGuardar(
                        u.Id,
                        AccionesAuditoriaCuenta.IntentoRestablecimientoRechazado,
                        new EventoCicloVidaCuentaPayload
                        {
                            IdUsuarioAfectado = u.Id,
                            IdClienteAfectado = idCliente,
                            EstadoAnterior = EstadosRegistro.Inactivo,
                            EstadoNuevo = EstadosRegistro.Inactivo,
                            Motivo = elig.MotivoRechazo,
                            Origen = "Autogestion"
                        },
                        ResultadosAuditoria.Error);

                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                    return ServiceResult<Usuario>.Fail(elig.MotivoRechazo);
                }

                u.Estado = EstadosRegistro.Activo;
                u.LockoutEnd = null;
                u.SecurityStamp = Guid.NewGuid().ToString();
                u.ConcurrencyStamp = Guid.NewGuid().ToString();

                _cuentaAuditoria.AgregarEventoSinGuardar(
                    u.Id,
                    AccionesAuditoriaCuenta.RestablecimientoClienteVoluntario,
                    new EventoCicloVidaCuentaPayload
                    {
                        IdUsuarioAfectado = u.Id,
                        IdClienteAfectado = idCliente,
                        EstadoAnterior = EstadosRegistro.Inactivo,
                        EstadoNuevo = EstadosRegistro.Activo,
                        Motivo = "Restablecimiento voluntario dentro del plazo vigente",
                        DiasRestablecimiento = elig.DiasRestablecimientoAplicados,
                        Origen = "Autogestion"
                    });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Usuario>.Ok(u, "Tu cuenta fue restablecida correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Usuario>.Fail("No se pudo restablecer tu cuenta. No se realizaron cambios.");
            }
        }
    }
}

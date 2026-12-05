using System.Security.Claims;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    /// <summary>
    /// Orquesta los datos públicos de solo lectura de la landing page, la resolución de navegación
    /// por rol autenticado y la configuración comercial opcional del establecimiento.
    /// </summary>
    public class LandingService
    {
        private readonly ServicioService _servicioService;
        private readonly PeluqueroService _peluqueroService;
        private readonly PromocionService _promocionService;
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment? _env;
        private readonly IConfiguration? _configuration;
        private readonly ILogger<LandingService>? _logger;

        public LandingService(
            ServicioService servicioService,
            PeluqueroService peluqueroService,
            PromocionService promocionService,
            ApplicationDbContext context,
            IWebHostEnvironment? env = null,
            IConfiguration? configuration = null,
            ILogger<LandingService>? logger = null)
        {
            _servicioService = servicioService;
            _peluqueroService = peluqueroService;
            _promocionService = promocionService;
            _context = context;
            _env = env;
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<LandingPaginaVm> ObtenerDatosLandingAsync(ClaimsPrincipal? user)
        {
            var vm = new LandingPaginaVm
            {
                Contacto = ObtenerContactoConfigurado(),
                Usuario = await ResolverUsuarioNavSafelyAsync(user)
            };

            try
            {
                var fechaSalon = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

                vm.Servicios = await _servicioService.ObtenerCatalogoPublicoAsync();
                vm.Profesionales = await _peluqueroService.ObtenerProfesionalesPublicosAsync();
                foreach (var prof in vm.Profesionales)
                {
                    prof.FotoPerfil = ResolverFotoPublicaExistente(prof.FotoPerfil);
                }

                vm.Promociones = await _promocionService.ObtenerPromocionesPublicasVigentesAsync(fechaSalon);
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Error al cargar el catálogo público para la landing page.");
                vm.HuboErrorCargaDatos = true;
                vm.MensajeErrorCarga = "En este momento no pudimos actualizar la información en línea. Por favor, intentá nuevamente en unos instantes.";
            }

            return vm;
        }

        private async Task<LandingUsuarioNavVm> ResolverUsuarioNavSafelyAsync(ClaimsPrincipal? user)
        {
            var visitante = new LandingUsuarioNavVm
            {
                EstaAutenticado = false,
                UrlReservarTurno = "/Identity/Account/Login?returnUrl=%2FAutogestion%2FReservarTurno",
                MostrarModalReservaInformativa = false
            };

            if (user?.Identity?.IsAuthenticated != true)
                return visitante;

            var idClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idClaim, out var userId) || userId <= 0)
                return visitante;

            try
            {
                var usuario = await _context.Usuarios
                    .AsNoTracking()
                    .Include(u => u.Rol)
                    .FirstOrDefaultAsync(u => u.Id == userId);

                if (usuario == null || !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                    return visitante;

                var rolNombre = usuario.Rol?.Name?.Trim() ?? string.Empty;
                var nombreMostrar = $"{usuario.Nombre} {usuario.Apellido}".Trim();
                if (string.IsNullOrWhiteSpace(nombreMostrar))
                    nombreMostrar = usuario.Email ?? "Usuario";

                if (string.Equals(rolNombre, NombresRol.Administrador, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(rolNombre, NombresRol.Recepcionista, StringComparison.OrdinalIgnoreCase))
                {
                    return new LandingUsuarioNavVm
                    {
                        EstaAutenticado = true,
                        NombreMostrar = nombreMostrar,
                        RolNombre = rolNombre,
                        EsPersonalAdministrativo = true,
                        UrlDestinoPrincipal = "/Home/Index",
                        TextoDestinoPrincipal = "Panel administrativo",
                        UrlReservarTurno = "/Turnos/Create",
                        MostrarModalReservaInformativa = false
                    };
                }

                if (string.Equals(rolNombre, NombresRol.Peluquero, StringComparison.OrdinalIgnoreCase))
                {
                    return new LandingUsuarioNavVm
                    {
                        EstaAutenticado = true,
                        NombreMostrar = nombreMostrar,
                        RolNombre = NombresRol.Peluquero,
                        EsPeluquero = true,
                        UrlDestinoPrincipal = "/Peluqueros/MiPerfil",
                        TextoDestinoPrincipal = "Mi Perfil",
                        UrlReservarTurno = "/Turnos/Create",
                        MostrarModalReservaInformativa = false
                    };
                }

                if (string.Equals(rolNombre, NombresRol.Cliente, StringComparison.OrdinalIgnoreCase))
                {
                    var tieneClienteAsociado = await _context.Clientes
                        .AsNoTracking()
                        .AnyAsync(c => c.IdUsuario == usuario.Id);

                    var tieneRolIdentity = await _context.UserRoles
                        .AsNoTracking()
                        .Join(_context.Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
                        .AnyAsync(x => x.UserId == usuario.Id && x.Name != null && x.Name.ToLower() == NombresRol.Cliente.ToLower());

                    var cuentaCompleta = usuario.EmailConfirmed
                        && !string.IsNullOrWhiteSpace(usuario.PasswordHash)
                        && tieneClienteAsociado
                        && tieneRolIdentity;

                    if (cuentaCompleta)
                    {
                        return new LandingUsuarioNavVm
                        {
                            EstaAutenticado = true,
                            NombreMostrar = nombreMostrar,
                            RolNombre = NombresRol.Cliente,
                            EsCliente = true,
                            UrlDestinoPrincipal = "/Autogestion",
                            TextoDestinoPrincipal = "Mi Portal",
                            UrlReservarTurno = "/Autogestion/ReservarTurno",
                            MostrarModalReservaInformativa = false,
                            UrlPortalClienteFuturo = "/Autogestion"
                        };
                    }

                    return new LandingUsuarioNavVm
                    {
                        EstaAutenticado = true,
                        NombreMostrar = nombreMostrar,
                        RolNombre = NombresRol.Cliente,
                        EsCliente = true,
                        UrlDestinoPrincipal = null,
                        TextoDestinoPrincipal = null,
                        UrlReservarTurno = null,
                        MostrarModalReservaInformativa = true,
                        UrlPortalClienteFuturo = null
                    };
                }

                return visitante;
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo consultar el rol del usuario autenticado al cargar la landing page.");
                return visitante;
            }
        }

        private string? ResolverFotoPublicaExistente(string? fotoPerfil)
        {
            if (string.IsNullOrWhiteSpace(fotoPerfil))
                return null;

            var limpia = fotoPerfil.Trim();
            if (limpia.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                limpia.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                return limpia;
            }

            if (!limpia.StartsWith("/", StringComparison.Ordinal) || limpia.Contains("..", StringComparison.Ordinal))
                return null;

            if (string.IsNullOrWhiteSpace(_env?.WebRootPath))
                return limpia;

            var rel = limpia.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
            var fullPath = Path.Combine(_env.WebRootPath, rel);
            return File.Exists(fullPath) ? limpia : null;
        }

        private LandingContactoVm ObtenerContactoConfigurado()
        {
            if (_configuration == null)
                return new LandingContactoVm();

            var sec = _configuration.GetSection("SalonContacto");
            static string? Limpiar(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();
            static string? LimpiarUrl(string? v)
            {
                var t = Limpiar(v);
                if (t == null) return null;
                return t.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                       t.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    ? t
                    : null;
            }

            return new LandingContactoVm
            {
                Direccion = Limpiar(sec["Direccion"]),
                HorariosAtencion = Limpiar(sec["HorariosAtencion"]),
                TelefonoComercial = Limpiar(sec["TelefonoComercial"]),
                CorreoComercial = Limpiar(sec["CorreoComercial"]),
                InstagramUrl = LimpiarUrl(sec["InstagramUrl"]),
                FacebookUrl = LimpiarUrl(sec["FacebookUrl"]),
                WhatsAppUrl = LimpiarUrl(sec["WhatsAppUrl"])
            };
        }
    }
}

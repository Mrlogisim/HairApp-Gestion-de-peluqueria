using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace HairApp.Controllers
{
    [Authorize]
    public class PeluquerosController : Controller
    {
        private static readonly string[] ExtensionesFotoPermitidas = [".jpg", ".jpeg", ".png", ".webp"];
        private const long MaxBytesFotoPerfil = 2 * 1024 * 1024;

        private readonly PeluqueroService _peluqueroService;
        private readonly AgendaPeluqueroService _agendaService;
        private readonly ServicioService _servicioService;
        private readonly UserManager<Usuario> _userManager;
        private readonly SignInManager<Usuario> _signInManager;
        private readonly IWebHostEnvironment _env;

        public PeluquerosController(
            PeluqueroService peluqueroService,
            AgendaPeluqueroService agendaService,
            ServicioService servicioService,
            UserManager<Usuario> userManager,
            SignInManager<Usuario> signInManager,
            IWebHostEnvironment env)
        {
            _peluqueroService = peluqueroService;
            _agendaService = agendaService;
            _servicioService = servicioService;
            _userManager = userManager;
            _signInManager = signInManager;
            _env = env;
        }

        private int? ObtenerUsuarioIdActual()
        {
            var raw = _userManager.GetUserId(User);
            return int.TryParse(raw, out var id) && id > 0 ? id : null;
        }

        private string PrimerErrorModelState(string fallback) =>
            ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? fallback;

        private async Task<(bool Ok, string? UrlRelativa, string? RutaFisicaGuardada, string? Error)> ProcesarFotoArchivoAsync(IFormFile? archivo)
        {
            if (archivo == null || archivo.Length == 0)
                return (true, null, null, null);

            if (archivo.Length > MaxBytesFotoPerfil)
                return (false, null, null, "La foto de perfil no puede superar los 2 MB.");

            var ext = Path.GetExtension(archivo.FileName).ToLowerInvariant();
            if (!ExtensionesFotoPermitidas.Contains(ext))
                return (false, null, null, "Formato de imagen no válido. Solo se permiten archivos JPG, PNG o WEBP.");

            var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
                ? Path.Combine(_env.ContentRootPath, "wwwroot")
                : _env.WebRootPath;
            var carpeta = Path.Combine(webRoot, "uploads", "perfiles");
            Directory.CreateDirectory(carpeta);

            var nombreArchivo = $"{Guid.NewGuid():N}{ext}";
            var rutaFisica = Path.Combine(carpeta, nombreArchivo);

            await using (var stream = new FileStream(rutaFisica, FileMode.Create))
            {
                await archivo.CopyToAsync(stream);
            }

            return (true, $"/uploads/perfiles/{nombreArchivo}", rutaFisica, null);
        }

        private static void LimpiarArchivoTemporal(string? rutaFisica)
        {
            if (string.IsNullOrWhiteSpace(rutaFisica))
                return;

            try
            {
                if (System.IO.File.Exists(rutaFisica))
                    System.IO.File.Delete(rutaFisica);
            }
            catch
            {
            }
        }

        // ==================================================================
        // OPERACIONES ADMINISTRATIVAS (SOLO ADMINISTRADOR ACTIVO)
        // ==================================================================
        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> Index(
            string? search = null,
            string? estado = null,
            int? idServicio = null,
            int pagina = 1,
            int cantidadPorPagina = 10)
        {
            var vm = await _peluqueroService.BuscarPeluquerosAsync(new PeluqueroFiltroDto
            {
                Search = search,
                Estado = string.IsNullOrWhiteSpace(estado) ? EstadosRegistro.Activo : estado,
                IdServicio = idServicio,
                Pagina = pagina,
                CantidadPorPagina = cantidadPorPagina
            });

            return View(vm);
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de peluquero no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var detalle = await _peluqueroService.ObtenerPeluqueroPorIdAsync(
                id.Value,
                ObtenerUsuarioIdActual(),
                registrarAuditoriaConsulta: true);

            if (detalle == null)
            {
                TempData["Error"] = "Peluquero no encontrado.";
                return RedirectToAction(nameof(Index));
            }

            return View(detalle);
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> Create()
        {
            ViewBag.ServiciosActivos = await _servicioService.ObtenerTodosAsync();

            var modelo = new PeluqueroCrearDto
            {
                FechaContratacion = DateOnly.FromDateTime(DateTime.Today),
                AgendaFechaDesde = DateOnly.FromDateTime(DateTime.Today),
                AgendaEstado = EstadosRegistro.Activo,
                Horarios =
                [
                    new HorarioSemanalInputDto
                    {
                        DiaSemana = DiasSemanaIso.Lunes,
                        TipoTurno = TiposTurnoHorario.Maniana,
                        HoraInicio = new TimeOnly(8, 0),
                        HoraFin = new TimeOnly(12, 0)
                    }
                ]
            };

            return View(modelo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> Create(PeluqueroCrearDto dto, IFormFile? fotoArchivo = null)
        {
            ViewBag.ServiciosActivos = await _servicioService.ObtenerTodosAsync();
            dto.Horarios ??= new List<HorarioSemanalInputDto>();
            dto.ExcepcionesIniciales ??= new List<ExcepcionHorarioInputDto>();
            dto.ServiciosIds ??= new List<int>();

            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos ingresados para el peluquero.");
                return View(dto);
            }

            string? rutaArchivoNuevo = null;
            if (fotoArchivo != null && fotoArchivo.Length > 0)
            {
                var fotoRes = await ProcesarFotoArchivoAsync(fotoArchivo);
                if (!fotoRes.Ok)
                {
                    ModelState.AddModelError(nameof(dto.FotoPerfil), fotoRes.Error!);
                    TempData["Error"] = fotoRes.Error;
                    return View(dto);
                }
                dto.FotoPerfil = fotoRes.UrlRelativa;
                rutaArchivoNuevo = fotoRes.RutaFisicaGuardada;
            }

            var res = await _peluqueroService.CrearPeluqueroAsync(dto, ObtenerUsuarioIdActual());
            if (!res.Succeeded)
            {
                LimpiarArchivoTemporal(rutaArchivoNuevo);
                var fieldKey = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(fieldKey, res.Message);
                TempData["Error"] = res.Message;
                return View(dto);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de peluquero no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var detalle = await _peluqueroService.ObtenerPeluqueroPorIdAsync(id.Value);
            if (detalle == null)
            {
                TempData["Error"] = "Peluquero no encontrado.";
                return RedirectToAction(nameof(Index));
            }

            var serviciosDisp = await CombinarServiciosEditablesAsync(detalle);

            var vm = new PeluqueroEdicionPaginaVm
            {
                Peluquero = new PeluqueroEditarDto
                {
                    Id = detalle.IdPeluquero,
                    Nombre = detalle.Nombre,
                    Apellido = detalle.Apellido,
                    Dni = detalle.Dni ?? string.Empty,
                    Telefono = detalle.Telefono ?? string.Empty,
                    Email = detalle.Email ?? string.Empty,
                    FotoPerfil = detalle.FotoPerfil,
                    FechaContratacion = detalle.FechaContratacion,
                    Descripcion = detalle.Descripcion,
                    Comision = detalle.Comision,
                    Especialidad = detalle.Especialidad,
                    ServiciosIds = detalle.Servicios.Select(s => s.IdServicio).ToList()
                },
                EstadoCuenta = detalle.Estado,
                ServiciosDisponibles = serviciosDisp,
                Agendas = detalle.Agendas,
                CantidadTurnosFuturosActivos = detalle.CantidadTurnosFuturosActivos
            };

            return View(vm);
        }

        private async Task<List<Servicio>> CombinarServiciosEditablesAsync(PeluqueroDetalleVm? detalle)
        {
            var activos = await _servicioService.ObtenerTodosAsync();
            var ids = activos.Select(s => s.Id_servicio).ToHashSet();

            if (detalle != null)
            {
                foreach (var asoc in detalle.Servicios)
                {
                    if (!ids.Contains(asoc.IdServicio))
                    {
                        activos.Add(new Servicio
                        {
                            Id_servicio = asoc.IdServicio,
                            Nombre = $"{asoc.Nombre} (Inactivo)",
                            Precio = asoc.Precio,
                            Duracion = asoc.Duracion,
                            Estado = asoc.Estado
                        });
                    }
                }
            }

            return activos.OrderBy(s => s.Nombre).ToList();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> Edit(int id, PeluqueroEditarDto dto, IFormFile? fotoArchivo = null)
        {
            if (id != dto.Id)
            {
                TempData["Error"] = "El identificador del peluquero no coincide.";
                return RedirectToAction(nameof(Index));
            }

            dto.ServiciosIds ??= new List<int>();

            async Task<IActionResult> DevolverVistaConEstadoAsync(string? errorMsg = null)
            {
                if (!string.IsNullOrWhiteSpace(errorMsg))
                    TempData["Error"] = errorMsg;

                var detalle = await _peluqueroService.ObtenerPeluqueroPorIdAsync(id);
                var vm = new PeluqueroEdicionPaginaVm
                {
                    Peluquero = dto,
                    EstadoCuenta = detalle?.Estado ?? EstadosRegistro.Activo,
                    ServiciosDisponibles = await CombinarServiciosEditablesAsync(detalle),
                    Agendas = detalle?.Agendas ?? new List<AgendaPeluqueroResumenVm>(),
                    CantidadTurnosFuturosActivos = detalle?.CantidadTurnosFuturosActivos ?? 0
                };
                return View(vm);
            }

            if (!ModelState.IsValid)
                return await DevolverVistaConEstadoAsync(PrimerErrorModelState("Datos inválidos. Corrija e intente nuevamente."));

            string? rutaArchivoNuevo = null;
            if (fotoArchivo != null && fotoArchivo.Length > 0)
            {
                var fotoRes = await ProcesarFotoArchivoAsync(fotoArchivo);
                if (!fotoRes.Ok)
                {
                    ModelState.AddModelError(nameof(dto.FotoPerfil), fotoRes.Error!);
                    return await DevolverVistaConEstadoAsync(fotoRes.Error);
                }
                dto.FotoPerfil = fotoRes.UrlRelativa;
                rutaArchivoNuevo = fotoRes.RutaFisicaGuardada;
            }

            var res = await _peluqueroService.ModificarPeluqueroAsync(dto, ObtenerUsuarioIdActual());
            if (!res.Succeeded)
            {
                LimpiarArchivoTemporal(rutaArchivoNuevo);
                var fieldKey = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(fieldKey, res.Message);
                return await DevolverVistaConEstadoAsync(res.Message);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = dto.Id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> DarDeBaja(int id)
        {
            var res = await _peluqueroService.DarDeBajaPeluqueroAsync(id, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public Task<IActionResult> DeleteConfirmed(int id) => DarDeBaja(id);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> Restablecer(int id)
        {
            var res = await _peluqueroService.RestablecerPeluqueroAsync(id, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> CambiarEstado(int id, bool activo)
        {
            var res = activo
                ? await _peluqueroService.RestablecerPeluqueroAsync(id, ObtenerUsuarioIdActual())
                : await _peluqueroService.DarDeBajaPeluqueroAsync(id, ObtenerUsuarioIdActual());

            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> CrearAgenda(AgendaCrearDto dto)
        {
            dto.Horarios ??= new List<HorarioSemanalInputDto>();
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos de vigencia y horarios de la agenda.");
                return RedirectToAction(nameof(Edit), new { id = dto.IdPeluquero });
            }

            var res = await _agendaService.CrearAgendaAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Edit), new { id = dto.IdPeluquero });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> ModificarAgenda(AgendaEditarDto dto)
        {
            dto.Horarios ??= new List<HorarioSemanalInputDto>();
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos modificados de la agenda.");
                return RedirectToAction(nameof(Edit), new { id = dto.IdPeluquero });
            }

            var res = await _agendaService.ModificarAgendaAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Edit), new { id = dto.IdPeluquero });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> RegistrarExcepcion(ExcepcionCrearDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los campos obligatorios de la excepción horaria.");
                return RedirectToAction(nameof(Edit), new { id = dto.IdPeluquero });
            }

            var res = await _agendaService.RegistrarExcepcionHorarioAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Edit), new { id = dto.IdPeluquero });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> ModificarExcepcion(ExcepcionEditarDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos modificados de la excepción horaria.");
                return RedirectToAction(nameof(Edit), new { id = dto.IdPeluquero });
            }

            var res = await _agendaService.ModificarExcepcionHorarioAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Edit), new { id = dto.IdPeluquero });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> EliminarExcepcion(int idExcepcion, int idPeluquero)
        {
            var res = await _agendaService.EliminarExcepcionHorarioAsync(idExcepcion, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Edit), new { id = idPeluquero });
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<JsonResult> VerificarDni(string dni, int id = 0)
        {
            var existe = await _peluqueroService.ExisteDniAsync(dni, id);
            return Json(new { existe });
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<JsonResult> VerificarTelefono(string telefono, int id = 0)
        {
            var existe = await _peluqueroService.ExisteTelefonoAsync(telefono, id);
            return Json(new { existe });
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<JsonResult> VerificarEmail(string email, int id = 0)
        {
            var existe = await _peluqueroService.ExisteEmailAsync(email, id);
            return Json(new { existe });
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<JsonResult> BuscarServicios(string? search = null)
        {
            var activos = await _servicioService.ObtenerTodosAsync();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLowerInvariant();
                activos = activos
                    .Where(s => s.Nombre.ToLowerInvariant().Contains(term) ||
                                s.Descripcion.ToLowerInvariant().Contains(term))
                    .ToList();
            }

            return Json(activos.Select(s => new
            {
                id = s.Id_servicio,
                nombre = s.Nombre,
                precio = s.Precio,
                duracion = s.Duracion
            }));
        }

        // ==================================================================
        // PERFIL PERSONAL DEL PELUQUERO AUTENTICADO
        // ==================================================================
        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyPerfilPeluquero)]
        public async Task<IActionResult> MiPerfil()
        {
            var userId = ObtenerUsuarioIdActual();
            if (!userId.HasValue)
                return Challenge();

            var perfil = await _peluqueroService.ObtenerMiPerfilAsync(userId.Value);
            if (perfil == null)
                return Forbid();

            return View(perfil);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyPerfilPeluquero)]
        public async Task<IActionResult> EditarMiPerfil(
            [FromForm] PeluqueroPerfilEditarDto dto,
            IFormFile? fotoArchivo = null)
        {
            var userId = ObtenerUsuarioIdActual();
            if (!userId.HasValue)
                return Challenge();

            async Task<IActionResult> DevolverVistaPerfilAsync(string? errorMsg)
            {
                if (!string.IsNullOrWhiteSpace(errorMsg))
                    TempData["Error"] = errorMsg;

                var actual = await _peluqueroService.ObtenerMiPerfilAsync(userId.Value);
                if (actual == null)
                    return Forbid();

                actual.DatosPersonales = dto;
                return View("MiPerfil", actual);
            }

            if (!ModelState.IsValid)
                return await DevolverVistaPerfilAsync(PrimerErrorModelState("Verifique los datos personales ingresados."));

            string? rutaArchivoNuevo = null;
            if (fotoArchivo != null && fotoArchivo.Length > 0)
            {
                var fotoRes = await ProcesarFotoArchivoAsync(fotoArchivo);
                if (!fotoRes.Ok)
                {
                    ModelState.AddModelError(nameof(dto.FotoPerfil), fotoRes.Error!);
                    return await DevolverVistaPerfilAsync(fotoRes.Error);
                }
                dto.FotoPerfil = fotoRes.UrlRelativa;
                rutaArchivoNuevo = fotoRes.RutaFisicaGuardada;
            }

            var res = await _peluqueroService.ModificarMiPerfilAsync(userId.Value, dto);
            if (!res.Succeeded)
            {
                LimpiarArchivoTemporal(rutaArchivoNuevo);
                var fieldKey = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(fieldKey, res.Message);
                return await DevolverVistaPerfilAsync(res.Message);
            }

            if (res.Data != null)
            {
                await _signInManager.RefreshSignInAsync(res.Data);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(MiPerfil));
        }
    }
}

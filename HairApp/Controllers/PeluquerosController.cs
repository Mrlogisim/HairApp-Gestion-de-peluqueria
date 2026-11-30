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
        private readonly TurnoService? _turnoService;

        public PeluquerosController(
            PeluqueroService peluqueroService,
            AgendaPeluqueroService agendaService,
            ServicioService servicioService,
            UserManager<Usuario> userManager,
            SignInManager<Usuario> signInManager,
            IWebHostEnvironment env,
            TurnoService? turnoService = null)
        {
            _peluqueroService = peluqueroService;
            _agendaService = agendaService;
            _servicioService = servicioService;
            _userManager = userManager;
            _signInManager = signInManager;
            _env = env;
            _turnoService = turnoService;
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
        public async Task<IActionResult> Details(int? id, string? tab = null, int? agendaId = null)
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

            var tabNorm = (tab ?? "info").Trim().ToLowerInvariant();
            if (tabNorm is not ("info" or "agendas" or "horarios" or "excepciones"))
                tabNorm = "info";

            int agendaSel = 0;
            if (agendaId.HasValue && detalle.Agendas.Any(a => a.IdAgenda == agendaId.Value))
            {
                agendaSel = agendaId.Value;
            }
            else
            {
                agendaSel = (detalle.Agendas.FirstOrDefault(a => a.SituacionTemporal == SituacionTemporalAgenda.Vigente)
                             ?? detalle.Agendas.FirstOrDefault(a => a.SituacionTemporal == SituacionTemporalAgenda.Programada)
                             ?? detalle.Agendas.FirstOrDefault())?.IdAgenda ?? 0;
            }

            ViewBag.TabActiva = tabNorm;
            ViewBag.AgendaSeleccionadaId = agendaSel;
            return View(detalle);
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> Create()
        {
            ViewBag.ServiciosActivos = await _servicioService.ObtenerTodosAsync();

            var hoySalon = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var modelo = new PeluqueroCrearDto
            {
                FechaContratacion = hoySalon,
                AgendaFechaDesde = hoySalon,
                AgendaFechaHasta = hoySalon.AddMonths(1),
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

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> CrearAgenda(int? id, int? idPeluquero = null)
        {
            var targetId = id ?? idPeluquero ?? 0;
            if (targetId <= 0)
            {
                TempData["Error"] = "Identificador de peluquero no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var detalle = await _peluqueroService.ObtenerPeluqueroPorIdAsync(targetId);
            if (detalle == null)
            {
                TempData["Error"] = "Peluquero no encontrado.";
                return RedirectToAction(nameof(Index));
            }

            var hoySalon = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));
            var vm = new AgendaFormularioVm
            {
                EsEdicion = false,
                IdPeluquero = detalle.IdPeluquero,
                NombrePeluquero = $"{detalle.Nombre} {detalle.Apellido}".Trim(),
                EstadoCuentaPeluquero = detalle.Estado,
                CantidadTurnosFuturosActivos = detalle.CantidadTurnosFuturosActivos,
                FechaDesde = hoySalon,
                FechaHasta = hoySalon.AddMonths(1),
                Estado = EstadosRegistro.Activo,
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

            return View("CrearAgenda", vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> CrearAgenda(AgendaCrearDto dto)
        {
            dto.Horarios ??= new List<HorarioSemanalInputDto>();

            async Task<IActionResult> DevolverVistaCrearAsync(string? errorMsg)
            {
                var detalle = await _peluqueroService.ObtenerPeluqueroPorIdAsync(dto.IdPeluquero);
                if (detalle == null)
                {
                    TempData["Error"] = "El peluquero indicado no existe.";
                    return RedirectToAction(nameof(Index));
                }

                if (!string.IsNullOrWhiteSpace(errorMsg))
                    TempData["Error"] = errorMsg;

                var vm = new AgendaFormularioVm
                {
                    EsEdicion = false,
                    IdPeluquero = detalle.IdPeluquero,
                    NombrePeluquero = $"{detalle.Nombre} {detalle.Apellido}".Trim(),
                    EstadoCuentaPeluquero = detalle.Estado,
                    CantidadTurnosFuturosActivos = detalle.CantidadTurnosFuturosActivos,
                    FechaDesde = dto.FechaDesde,
                    FechaHasta = dto.FechaHasta,
                    Estado = string.IsNullOrWhiteSpace(dto.Estado) ? EstadosRegistro.Activo : dto.Estado,
                    Horarios = dto.Horarios
                };
                return View("CrearAgenda", vm);
            }

            if (!ModelState.IsValid)
                return await DevolverVistaCrearAsync(PrimerErrorModelState("Verifique los datos de vigencia y horarios de la agenda."));

            var res = await _agendaService.CrearAgendaAsync(dto, ObtenerUsuarioIdActual());
            if (!res.Succeeded)
            {
                var fieldKey = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(fieldKey, res.Message);
                return await DevolverVistaCrearAsync(res.Message);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = dto.IdPeluquero, tab = "agendas", agendaId = res.Data?.IdAgenda });
        }

        [HttpGet]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> EditarAgenda(int? id)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de agenda no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var agenda = await _agendaService.ObtenerAgendaPorIdAsync(id.Value);
            if (agenda == null)
            {
                TempData["Error"] = "La agenda indicada no existe.";
                return RedirectToAction(nameof(Index));
            }

            var detalle = await _peluqueroService.ObtenerPeluqueroPorIdAsync(agenda.IdPeluquero);
            if (detalle == null)
            {
                TempData["Error"] = "El peluquero asociado no existe.";
                return RedirectToAction(nameof(Index));
            }

            var vm = new AgendaFormularioVm
            {
                EsEdicion = true,
                IdPeluquero = detalle.IdPeluquero,
                NombrePeluquero = $"{detalle.Nombre} {detalle.Apellido}".Trim(),
                EstadoCuentaPeluquero = detalle.Estado,
                IdAgenda = agenda.IdAgenda,
                SituacionTemporalActual = agenda.SituacionTemporal,
                EsAgendaLegacySinFechaHasta = agenda.EsAgendaSinFechaFin,
                CantidadExcepcionesExistentes = agenda.Excepciones.Count,
                CantidadTurnosFuturosActivos = detalle.CantidadTurnosFuturosActivos,
                FechaDesde = agenda.FechaDesde,
                FechaHasta = agenda.FechaHasta,
                Estado = agenda.Estado,
                Horarios = agenda.HorariosSemanales.Select(h => new HorarioSemanalInputDto
                {
                    IdHorarioDetalle = h.IdHorarioDetalle,
                    DiaSemana = h.DiaSemana,
                    TipoTurno = h.TipoTurno,
                    HoraInicio = h.HoraInicio,
                    HoraFin = h.HoraFin
                }).ToList()
            };

            return View("EditarAgenda", vm);
        }

        private async Task<IActionResult> ProcesarEdicionAgendaAsync(AgendaEditarDto dto)
        {
            dto.Horarios ??= new List<HorarioSemanalInputDto>();

            async Task<IActionResult> DevolverVistaEditarAsync(string? errorMsg)
            {
                var agendaActual = await _agendaService.ObtenerAgendaPorIdAsync(dto.IdAgenda);
                var idPel = agendaActual?.IdPeluquero ?? dto.IdPeluquero;
                var detalle = idPel > 0 ? await _peluqueroService.ObtenerPeluqueroPorIdAsync(idPel) : null;
                if (agendaActual == null || detalle == null)
                {
                    TempData["Error"] = errorMsg ?? "La agenda indicada no existe.";
                    return RedirectToAction(nameof(Index));
                }

                if (!string.IsNullOrWhiteSpace(errorMsg))
                    TempData["Error"] = errorMsg;

                var vm = new AgendaFormularioVm
                {
                    EsEdicion = true,
                    IdPeluquero = detalle.IdPeluquero,
                    NombrePeluquero = $"{detalle.Nombre} {detalle.Apellido}".Trim(),
                    EstadoCuentaPeluquero = detalle.Estado,
                    IdAgenda = agendaActual.IdAgenda,
                    SituacionTemporalActual = agendaActual.SituacionTemporal,
                    EsAgendaLegacySinFechaHasta = agendaActual.EsAgendaSinFechaFin,
                    CantidadExcepcionesExistentes = agendaActual.Excepciones.Count,
                    CantidadTurnosFuturosActivos = detalle.CantidadTurnosFuturosActivos,
                    FechaDesde = dto.FechaDesde,
                    FechaHasta = dto.FechaHasta,
                    Estado = string.IsNullOrWhiteSpace(dto.Estado) ? agendaActual.Estado : dto.Estado,
                    Horarios = dto.Horarios
                };
                return View("EditarAgenda", vm);
            }

            if (!ModelState.IsValid)
                return await DevolverVistaEditarAsync(PrimerErrorModelState("Verifique los datos modificados de la agenda."));

            var res = await _agendaService.ModificarAgendaAsync(dto, ObtenerUsuarioIdActual());
            if (!res.Succeeded)
            {
                var fieldKey = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(fieldKey, res.Message);
                return await DevolverVistaEditarAsync(res.Message);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = dto.IdPeluquero, tab = "agendas", agendaId = dto.IdAgenda });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public Task<IActionResult> EditarAgenda(AgendaEditarDto dto) => ProcesarEdicionAgendaAsync(dto);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public Task<IActionResult> ModificarAgenda(AgendaEditarDto dto) => ProcesarEdicionAgendaAsync(dto);

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> EliminarAgenda(int idAgenda, int idPeluquero)
        {
            var res = await _agendaService.EliminarAgendaLogicaAsync(idAgenda, idPeluquero, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = idPeluquero, tab = "agendas", agendaId = idAgenda });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> RegistrarExcepcion(ExcepcionCrearDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los campos obligatorios de la excepción horaria.");
                return RedirectToAction(nameof(Details), new { id = dto.IdPeluquero, tab = "excepciones", agendaId = dto.IdAgenda });
            }

            var res = await _agendaService.RegistrarExcepcionHorarioAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = dto.IdPeluquero, tab = "excepciones", agendaId = dto.IdAgenda });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> ModificarExcepcion(ExcepcionEditarDto dto, int? idAgenda = null)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos modificados de la excepción horaria.");
                return RedirectToAction(nameof(Details), new { id = dto.IdPeluquero, tab = "excepciones", agendaId = idAgenda });
            }

            var res = await _agendaService.ModificarExcepcionHorarioAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = dto.IdPeluquero, tab = "excepciones", agendaId = res.Data?.IdAgenda ?? idAgenda });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Policy = PoliticasPeluqueros.PolicyGestionPeluqueros)]
        public async Task<IActionResult> EliminarExcepcion(int idExcepcion, int idPeluquero, int? idAgenda = null)
        {
            var res = await _agendaService.EliminarExcepcionHorarioAsync(idExcepcion, ObtenerUsuarioIdActual(), idPeluquero);
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = idPeluquero, tab = "excepciones", agendaId = idAgenda });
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
        public async Task<IActionResult> MiPerfil(int? agendaId = null)
        {
            var userId = ObtenerUsuarioIdActual();
            if (!userId.HasValue)
                return Challenge();

            var perfil = await _peluqueroService.ObtenerMiPerfilAsync(userId.Value);
            if (perfil == null)
                return Forbid();

            if (_turnoService != null)
            {
                var actor = await _turnoService.ObtenerContextoActorAsync(userId.Value);
                if (actor != null)
                {
                    var (hoy, proximos, historial) = await _turnoService.ObtenerResumenTurnosPeluqueroAsync(perfil.IdPeluquero, actor);
                    perfil.TurnosHoy = hoy;
                    perfil.ProximosTurnos = proximos;
                    perfil.HistorialTurnosConcluidos = historial;
                }
            }

            int agendaSel = 0;
            if (agendaId.HasValue && perfil.Agendas.Any(a => a.IdAgenda == agendaId.Value))
            {
                agendaSel = agendaId.Value;
            }
            else
            {
                agendaSel = (perfil.Agendas.FirstOrDefault(a => a.SituacionTemporal == SituacionTemporalAgenda.Vigente)
                             ?? perfil.Agendas.FirstOrDefault(a => a.SituacionTemporal == SituacionTemporalAgenda.Programada)
                             ?? perfil.Agendas.FirstOrDefault())?.IdAgenda ?? 0;
            }

            ViewBag.AgendaSeleccionadaId = agendaSel;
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

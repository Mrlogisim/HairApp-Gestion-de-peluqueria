using System.Text.Json;
using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace HairApp.Controllers
{
    [Authorize(Policy = PoliticasTurnos.PolicyGestionTurnos)]
    public class TurnosController : Controller
    {
        private readonly TurnoService _turnoService;
        private readonly UserManager<Usuario> _userManager;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public TurnosController(TurnoService turnoService, UserManager<Usuario> userManager)
        {
            _turnoService = turnoService;
            _userManager = userManager;
        }

        private int? ObtenerUsuarioIdActual()
        {
            var raw = _userManager.GetUserId(User);
            return int.TryParse(raw, out var id) && id > 0 ? id : null;
        }

        private async Task<ActorTurnoContexto?> ObtenerActorAsync()
        {
            var userId = ObtenerUsuarioIdActual();
            return userId.HasValue ? await _turnoService.ObtenerContextoActorAsync(userId.Value) : null;
        }

        private string PrimerErrorModelState(string fallback) =>
            ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? fallback;

        // ==================================================================
        // UC-06: CONSULTAR TURNOS Y CALENDARIO
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Index([FromQuery] TurnoFiltroDto filtro)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var vm = await _turnoService.ConsultarTurnosAsync(filtro ?? new TurnoFiltroDto(), actor, registrarAuditoria: true);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Calendario(
            DateOnly? fecha = null,
            string vista = "semana",
            int? idPeluquero = null)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var vm = await _turnoService.ObtenerCalendarioAsync(fecha, vista, idPeluquero, actor);
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de turno no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var detalle = await _turnoService.ObtenerTurnoPorIdAsync(id.Value, actor, registrarAuditoria: true);
            if (detalle == null)
            {
                TempData["Error"] = "Turno no encontrado o sin autorización para visualizarlo.";
                return RedirectToAction(nameof(Index));
            }

            return View(detalle);
        }

        // ==================================================================
        // UC-02: RESERVAR TURNO (ANTICIPADA O ATENCIÓN ESPONTÁNEA)
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Create(
            bool espontaneo = false,
            DateOnly? fecha = null,
            int? idPeluquero = null,
            int? idCliente = null)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var vm = await _turnoService.PrepararFormularioCrearAsync(actor, espontaneo, fecha, idPeluquero, idCliente);
            if (vm == null)
                return Forbid();

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(TurnoCrearDto dto)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            dto.Asignaciones ??= new List<AsignacionServicioPeluqueroDto>();

            async Task<IActionResult> DevolverVistaCrearAsync(string? errorMsg)
            {
                if (!string.IsNullOrWhiteSpace(errorMsg))
                    TempData["Error"] = errorMsg;

                var vm = await _turnoService.PrepararFormularioCrearAsync(actor, dto.EsAtencionEspontanea, dto.Fecha, null);
                if (vm == null)
                    return Forbid();

                vm.InputCrear = dto;
                vm.TieneHoraInicioDefinida = dto.HoraInicio != default;
                vm.CatalogoInicial = await _turnoService.ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
                {
                    Fecha = dto.Fecha,
                    HoraInicio = dto.HoraInicio != default ? dto.HoraInicio : null,
                    HoraFinManual = dto.HoraFinManual,
                    EsAtencionEspontanea = dto.EsAtencionEspontanea,
                    AsignacionesSeleccionadas = dto.Asignaciones
                }, actor);
                vm.SimulacionInicial = await _turnoService.SimularReservaAsync(new TurnoSimulacionRequestDto
                {
                    EsAtencionEspontanea = dto.EsAtencionEspontanea,
                    Fecha = dto.Fecha,
                    HoraInicio = dto.HoraInicio,
                    HoraFinManual = dto.HoraFinManual,
                    IdClienteExistente = dto.IdClienteExistente,
                    IdPromocionSeleccionada = dto.IdPromocionSeleccionada,
                    Asignaciones = dto.Asignaciones
                }, actor);

                return View("Create", vm);
            }

            if (!ModelState.IsValid)
                return await DevolverVistaCrearAsync(PrimerErrorModelState("Verifique los datos ingresados para la reserva."));

            var res = await _turnoService.ReservarTurnoAsync(dto, actor.IdUsuario);
            if (!res.Succeeded || res.Data == null)
            {
                var fieldKey = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(fieldKey, res.Message);
                return await DevolverVistaCrearAsync(res.Message);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = res.Data.Id_Turno });
        }

        // ==================================================================
        // UC-04: MODIFICAR TURNO
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de turno no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var vm = await _turnoService.PrepararFormularioEditarAsync(id.Value, actor);
            if (vm == null)
            {
                TempData["Error"] = "El turno no existe, no admite modificaciones o no posee permisos para editarlo.";
                return RedirectToAction(nameof(Index));
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, TurnoEditarDto dto)
        {
            if (id != dto.IdTurno)
            {
                TempData["Error"] = "El identificador del turno no coincide.";
                return RedirectToAction(nameof(Index));
            }

            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            dto.Asignaciones ??= new List<AsignacionServicioPeluqueroDto>();

            async Task<IActionResult> DevolverVistaEditarAsync(string? errorMsg)
            {
                if (!string.IsNullOrWhiteSpace(errorMsg))
                    TempData["Error"] = errorMsg;

                var vm = await _turnoService.PrepararFormularioEditarAsync(id, actor);
                if (vm == null)
                    return RedirectToAction(nameof(Index));

                vm.InputEditar = dto;
                vm.TieneHoraInicioDefinida = dto.HoraInicio != default;
                vm.CatalogoInicial = await _turnoService.ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
                {
                    Fecha = dto.Fecha,
                    HoraInicio = dto.HoraInicio != default ? dto.HoraInicio : null,
                    HoraFinManual = dto.HoraFinManual,
                    IdTurnoExcluir = id,
                    AsignacionesSeleccionadas = dto.Asignaciones
                }, actor);
                vm.SimulacionInicial = await _turnoService.SimularReservaAsync(new TurnoSimulacionRequestDto
                {
                    IdTurnoExcluir = id,
                    Fecha = dto.Fecha,
                    HoraInicio = dto.HoraInicio,
                    HoraFinManual = dto.HoraFinManual,
                    IdClienteExistente = dto.IdClienteExistente,
                    IdPromocionSeleccionada = dto.IdPromocionSeleccionada,
                    Asignaciones = dto.Asignaciones
                }, actor);

                return View("Edit", vm);
            }

            if (!ModelState.IsValid)
                return await DevolverVistaEditarAsync(PrimerErrorModelState("Verifique los datos modificados del turno."));

            var res = await _turnoService.ModificarTurnoAsync(dto, actor.IdUsuario);
            if (!res.Succeeded)
            {
                var fieldKey = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(fieldKey, res.Message);
                return await DevolverVistaEditarAsync(res.Message);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = dto.IdTurno });
        }

        // ==================================================================
        // UC-03: REGISTRAR TURNO (FINALIZACIÓN + INVENTARIO + VENTA)
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Registrar(int? id)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de turno no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var vm = await _turnoService.PrepararPaginaRegistrarAsync(id.Value, actor);
            if (vm == null)
            {
                TempData["Error"] = "El turno no existe, ya fue cerrado o no tiene autorización para finalizarlo.";
                return RedirectToAction(nameof(Index));
            }

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Registrar(TurnoRegistrarFinalizacionDto dto)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            async Task<IActionResult> DevolverVistaRegistrarAsync(string? errorMsg)
            {
                if (!string.IsNullOrWhiteSpace(errorMsg))
                    TempData["Error"] = errorMsg;

                var vm = await _turnoService.PrepararPaginaRegistrarAsync(dto.IdTurno, actor);
                if (vm == null)
                    return RedirectToAction(nameof(Index));

                vm.Input = dto;
                return View("Registrar", vm);
            }

            if (!ModelState.IsValid)
                return await DevolverVistaRegistrarAsync(PrimerErrorModelState("Verifique los datos de finalización del turno."));

            var res = await _turnoService.RegistrarTurnoAsync(dto, actor.IdUsuario);
            if (!res.Succeeded)
            {
                var fieldKey = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(fieldKey, res.Message);
                return await DevolverVistaRegistrarAsync(res.Message);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = dto.IdTurno });
        }

        // ==================================================================
        // UC-05: CANCELAR Y CAMBIOS OPERATIVOS DE ESTADO
        // ==================================================================
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Cancelar(int id, string? motivo = null)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var res = await _turnoService.CancelarTurnoAsync(id, actor.IdUsuario, motivo);
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Details), new { id });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CambiarEstado(int id, string nuevoEstado)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var res = await _turnoService.CambiarEstadoOperativoAsync(id, nuevoEstado, actor.IdUsuario);
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Details), new { id });
        }

        // ==================================================================
        // BÚSQUEDAS Y CÁLCULO DINÁMICO (AJAX / JSON)
        // ==================================================================
        [HttpGet]
        public async Task<JsonResult> BuscarClientes(string? term = null)
        {
            var clientes = await _turnoService.BuscarClientesAsync(term, 20);
            return Json(clientes);
        }

        [HttpGet]
        public async Task<JsonResult> BuscarServicios(string? term = null)
        {
            var servicios = await _turnoService.BuscarServiciosActivosAsync(term);
            return Json(servicios);
        }

        [HttpGet]
        public async Task<JsonResult> ObtenerPeluquerosServicios(
            DateOnly fecha,
            [FromQuery] List<int> serviciosIds,
            TimeOnly? horaInicio = null,
            TimeOnly? horaFin = null,
            int? idTurnoExcluir = null)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Json(Array.Empty<object>());

            var data = await _turnoService.BuscarPeluquerosParaServiciosAsync(
                serviciosIds ?? new List<int>(),
                fecha,
                horaInicio,
                horaFin,
                idTurnoExcluir,
                actor);

            return Json(data);
        }

        [HttpGet]
        public async Task<JsonResult> ObtenerHorariosDisponibles(
            DateOnly fecha,
            string asignacionesJson,
            int? idTurnoExcluir = null,
            bool espontaneo = false)
        {
            List<AsignacionServicioPeluqueroDto> asignaciones = new();
            if (!string.IsNullOrWhiteSpace(asignacionesJson))
            {
                try
                {
                    asignaciones = JsonSerializer.Deserialize<List<AsignacionServicioPeluqueroDto>>(asignacionesJson, JsonOptions)
                                   ?? new List<AsignacionServicioPeluqueroDto>();
                }
                catch
                {
                    return Json(Array.Empty<object>());
                }
            }

            var slots = await _turnoService.ObtenerHorariosDisponiblesAsync(fecha, asignaciones, idTurnoExcluir, espontaneo);
            return Json(slots.Select(s => new
            {
                horaInicio = s.HoraInicio.ToString("HH:mm"),
                horaFin = s.HoraFin.ToString("HH:mm"),
                etiqueta = s.Etiqueta,
                disponible = s.Disponible
            }));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SimularReserva([FromBody] TurnoSimulacionRequestDto dto)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var sim = await _turnoService.SimularReservaAsync(dto ?? new TurnoSimulacionRequestDto(), actor);
            return Json(sim);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConsultarDisponibilidadServicios([FromBody] ServicioDisponibilidadRequestDto dto)
        {
            var actor = await ObtenerActorAsync();
            if (actor == null)
                return Forbid();

            var cat = await _turnoService.ConsultarDisponibilidadServiciosAsync(dto ?? new ServicioDisponibilidadRequestDto(), actor);
            return Json(cat);
        }
    }
}

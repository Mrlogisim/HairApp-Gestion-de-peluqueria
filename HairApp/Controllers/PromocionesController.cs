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
    [SoloPersonalInterno]
    public class PromocionesController : Controller
    {
        private readonly PromocionService _promocionService;
        private readonly ServicioService _servicioService;
        private readonly UserManager<Usuario> _userManager;

        public PromocionesController(
            PromocionService promocionService,
            ServicioService servicioService,
            UserManager<Usuario> userManager)
        {
            _promocionService = promocionService;
            _servicioService = servicioService;
            _userManager = userManager;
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

        [HttpGet]
        public async Task<IActionResult> Index(
            string? search = null,
            string? estado = null,
            string? tipoDescuento = null,
            bool soloVigentes = false,
            int pagina = 1,
            int cantidadPorPagina = 10)
        {
            var vm = await _promocionService.ObtenerPromocionesAsync(new PromocionFiltroDto
            {
                Search = search,
                Estado = string.IsNullOrWhiteSpace(estado) ? EstadosRegistro.Activo : estado,
                TipoDescuento = tipoDescuento,
                SoloVigentes = soloVigentes,
                Pagina = pagina,
                CantidadPorPagina = cantidadPorPagina
            });

            ViewBag.ServiciosActivos = await _servicioService.ObtenerTodosAsync();
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var detalle = await _promocionService.ObtenerPromocionPorIdAsync(id);
            if (detalle == null)
            {
                TempData["Error"] = "Promoción no encontrada.";
                return RedirectToAction(nameof(Index));
            }
            return View(detalle);
        }

        [HttpGet]
        public async Task<IActionResult> DetalleJson(int id)
        {
            var detalle = await _promocionService.ObtenerPromocionPorIdAsync(id);
            if (detalle == null)
                return NotFound(new { message = "Promoción no encontrada." });

            return Json(new
            {
                id = detalle.IdPromocion,
                nombre = detalle.Nombre,
                descripcion = detalle.Descripcion ?? string.Empty,
                tipoDescuento = detalle.TipoDescuento,
                valor = detalle.Valor,
                fechaInicio = detalle.FechaInicio.ToString("yyyy-MM-dd"),
                fechaFin = detalle.FechaFin.ToString("yyyy-MM-dd"),
                estado = detalle.Estado,
                estaVigenteHoy = detalle.EstaVigenteHoy,
                basePromocionable = detalle.BasePromocionable,
                descuentoEstimadoCombo = detalle.DescuentoEstimadoCombo,
                importeFinalCombo = detalle.ImporteFinalCombo,
                tieneAsignacionesConTurnoOConsumidas = detalle.TieneAsignacionesConTurnoOConsumidas,
                serviciosIds = detalle.Servicios.Select(s => s.IdServicio),
                servicios = detalle.Servicios.Select(s => new
                {
                    id = s.IdServicio,
                    nombre = s.Nombre,
                    precio = s.Precio,
                    estado = s.Estado
                })
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(PromocionCrearDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos ingresados para la promoción.");
                return RedirectToAction(nameof(Index));
            }

            var res = await _promocionService.CrearPromocionAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(PromocionEditarDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos modificados de la promoción.");
                return RedirectToAction(nameof(Index));
            }

            var res = await _promocionService.ModificarPromocionAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Desactivar(int id)
        {
            var res = await _promocionService.CambiarEstadoPromocionAsync(id, EstadosRegistro.Inactivo, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reactivar(int id)
        {
            var res = await _promocionService.CambiarEstadoPromocionAsync(id, EstadosRegistro.Activo, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Simulación en solo lectura de elegibilidad y cálculo para los servicios solicitados
        /// en la fecha de prestación indicada. No persiste cambios ni vincula Turnos ni Ventas.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SimularAplicacion([FromBody] SimularPromocionRequestDto? dto)
        {
            if (dto == null || dto.ServiciosIds == null || dto.ServiciosIds.Count == 0)
                return BadRequest(new { message = "Debe seleccionar al menos un servicio para evaluar promociones." });

            if (dto.IdPromocion.HasValue && dto.IdPromocion.Value > 0)
            {
                var eval = await _promocionService.EvaluarPromocionAsync(
                    dto.IdPromocion.Value,
                    dto.FechaPrestacion,
                    dto.ServiciosIds);

                if (eval == null)
                    return NotFound(new { message = "La promoción seleccionada no existe." });

                return Json(new
                {
                    fechaPrestacion = dto.FechaPrestacion.ToString("dd/MM/yyyy"),
                    subtotalSinDescuento = eval.SubtotalServiciosSolicitados,
                    maximoPromocionesPorTurno = 1,
                    promocionesAplicables = eval.EsAplicable ? new[] { eval } : Array.Empty<ResultadoEvaluacionPromocionVm>(),
                    promocionesNoAplicables = !eval.EsAplicable ? new[] { eval } : Array.Empty<ResultadoEvaluacionPromocionVm>()
                });
            }

            var resultado = await _promocionService.ObtenerPromocionesAplicablesAsync(
                dto.FechaPrestacion,
                dto.ServiciosIds);

            return Json(new
            {
                fechaPrestacion = resultado.FechaPrestacion.ToString("dd/MM/yyyy"),
                subtotalSinDescuento = resultado.SubtotalSinDescuento,
                maximoPromocionesPorTurno = resultado.MaximoPromocionesPorTurno,
                promocionesAplicables = resultado.PromocionesAplicables,
                promocionesNoAplicables = resultado.PromocionesNoAplicables
            });
        }
    }
}

using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace HairApp.Controllers
{
    [Authorize(Policy = PermisosSistema.PolicyGestionInventario)]
    public class TiposEquipamientoController : Controller
    {
        private readonly TipoEquipamientoService _tipoEquipamientoService;
        private readonly UserManager<Usuario> _userManager;

        public TiposEquipamientoController(
            TipoEquipamientoService tipoEquipamientoService,
            UserManager<Usuario> userManager)
        {
            _tipoEquipamientoService = tipoEquipamientoService;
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
            string? search,
            string? estado = null,
            int pagina = 1,
            int cantidadPorPagina = 10)
        {
            var vm = await _tipoEquipamientoService.BuscarAsync(new TipoEquipamientoFiltroDto
            {
                Search = search,
                Estado = string.IsNullOrWhiteSpace(estado) ? EstadosRegistro.Activo : estado,
                Pagina = pagina,
                CantidadPorPagina = cantidadPorPagina
            });
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var detalle = await _tipoEquipamientoService.ObtenerDetalleAsync(id);
            if (detalle == null)
            {
                TempData["Error"] = "Tipo de equipamiento no encontrado.";
                return RedirectToAction(nameof(Index));
            }
            return View(detalle);
        }

        [HttpGet]
        public async Task<IActionResult> DetalleJson(int id)
        {
            var detalle = await _tipoEquipamientoService.ObtenerDetalleAsync(id);
            if (detalle == null)
                return NotFound(new { message = "Tipo de equipamiento no encontrado." });

            return Json(new
            {
                id = detalle.IdTipoEquipamiento,
                nombre = detalle.Nombre,
                descripcion = detalle.Descripcion ?? string.Empty,
                estado = detalle.EstadoTipoEquipo,
                equipamientos = detalle.Equipamientos.Select(e => new
                {
                    id = e.IdEquipamiento,
                    nombre = e.Nombre,
                    marca = e.Marca ?? "-",
                    nroSerie = e.NroSerie ?? "-",
                    cantidad = e.Cantidad,
                    estado = e.Estado
                })
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(TipoEquipamientoCrearDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos ingresados para el tipo de equipamiento.");
                return RedirectToAction(nameof(Index));
            }

            var res = await _tipoEquipamientoService.CrearAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(TipoEquipamientoEditarDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos modificados del tipo de equipamiento.");
                return RedirectToAction(nameof(Index));
            }

            var res = await _tipoEquipamientoService.ModificarAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(int id)
        {
            var res = await _tipoEquipamientoService.EliminarAsync(id, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }
    }
}

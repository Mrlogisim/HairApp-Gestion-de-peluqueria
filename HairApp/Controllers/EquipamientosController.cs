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
    public class EquipamientosController : Controller
    {
        private readonly EquipamientoService _equipamientoService;
        private readonly TipoEquipamientoService _tipoEquipamientoService;
        private readonly UserManager<Usuario> _userManager;

        public EquipamientosController(
            EquipamientoService equipamientoService,
            TipoEquipamientoService tipoEquipamientoService,
            UserManager<Usuario> userManager)
        {
            _equipamientoService = equipamientoService;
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
            string? marca = null,
            int? idTipoEquipamiento = null,
            bool soloSinCategoria = false,
            string? estado = null,
            int pagina = 1,
            int cantidadPorPagina = 10)
        {
            var vm = await _equipamientoService.BuscarAsync(new EquipamientoFiltroDto
            {
                Search = search,
                Marca = marca,
                IdTipoEquipamiento = idTipoEquipamiento,
                SoloSinCategoria = soloSinCategoria,
                Estado = string.IsNullOrWhiteSpace(estado) ? EstadosEquipamiento.Activo : estado,
                Pagina = pagina,
                CantidadPorPagina = cantidadPorPagina
            });

            ViewBag.CategoriasActivas = await _tipoEquipamientoService.ObtenerActivosAsync();
            ViewBag.TodasCategorias = vm.CategoriasDisponibles;
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var detalle = await _equipamientoService.ObtenerDetalleAsync(id);
            if (detalle == null)
            {
                TempData["Error"] = "Equipamiento no encontrado.";
                return RedirectToAction(nameof(Index));
            }
            return View(detalle);
        }

        [HttpGet]
        public async Task<IActionResult> DetalleJson(int id)
        {
            var detalle = await _equipamientoService.ObtenerDetalleAsync(id);
            if (detalle == null)
                return NotFound(new { message = "Equipamiento no encontrado." });

            return Json(new
            {
                id = detalle.IdEquipamiento,
                nombre = detalle.Nombre,
                marca = detalle.Marca ?? string.Empty,
                nroSerie = detalle.NroSerie ?? string.Empty,
                cantidad = detalle.Cantidad,
                estado = detalle.Estado,
                tieneTurnosAsociados = detalle.TieneTurnosAsociados,
                categoriasIds = detalle.Categorias.Select(c => c.IdTipoEquipamiento),
                categorias = detalle.Categorias.Select(c => new
                {
                    id = c.IdTipoEquipamiento,
                    nombre = c.Nombre,
                    estado = c.EstadoTipoEquipo
                }),
                servicios = detalle.Servicios.Select(s => new
                {
                    id = s.IdServicio,
                    nombre = s.Nombre,
                    estado = s.Estado,
                    cantidadRequerida = s.CantidadRequerida,
                    tieneTurnos = s.TieneTurnos
                })
            });
        }

        [HttpGet]
        public async Task<IActionResult> ResumenEliminacion(int id)
        {
            var resumen = await _equipamientoService.ObtenerResumenEliminacionAsync(id);
            if (resumen == null)
                return NotFound(new { message = "Equipamiento no encontrado." });

            return Json(resumen);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(EquipamientoCrearDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos ingresados para el equipamiento.");
                return RedirectToAction(nameof(Index));
            }

            var res = await _equipamientoService.CrearAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(EquipamientoEditarDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos modificados del equipamiento.");
                return RedirectToAction(nameof(Index));
            }

            var res = await _equipamientoService.ModificarAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Desactivar(int id)
        {
            var res = await _equipamientoService.DesactivarAsync(id, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reactivar(int id)
        {
            var res = await _equipamientoService.ReactivarAsync(id, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(int id)
        {
            var res = await _equipamientoService.EliminarAsync(id, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }
    }
}

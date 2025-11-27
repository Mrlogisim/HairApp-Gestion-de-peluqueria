using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace HairApp.Controllers
{
    [Authorize]
    public class ServiciosController : Controller
    {
        private readonly ServicioService _servicioService;
        private readonly InsumoService _insumoService;

        // NOTA: VER SI QUITAR ESTO O NO
        private readonly ApplicationDbContext _context;

        public ServiciosController(ServicioService servicioService, InsumoService insumoService)
        {
            _servicioService = servicioService;
            _insumoService = insumoService;
        }

        // GET: Servicios (ACTUALIZADO con paginación)
        public async Task<IActionResult> Index(string search, int pagina = 1, int cantidadPorPagina = 10)
        {
            try
            {
                // Obtener datos paginados
                var (servicios, totalCount, totalPages) = await _servicioService.ObtenerPaginadosAsync(
                    pagina, cantidadPorPagina, search);

                // Pasar datos a la vista
                ViewBag.PaginaActual = pagina;
                ViewBag.TotalPaginas = totalPages;
                ViewBag.TotalRegistros = totalCount;
                ViewBag.CantidadPorPagina = cantidadPorPagina;
                ViewBag.Search = search;

                // Calcular rangos para mostrar
                ViewBag.RegistroInicio = totalCount == 0 ? 0 : ((pagina - 1) * cantidadPorPagina) + 1;
                ViewBag.RegistroFin = Math.Min(pagina * cantidadPorPagina, totalCount);

                return View(servicios);
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al cargar los servicios: " + ex.Message;
                return View(new List<Servicio>());
            }
        }

        // GET: Servicios/Details/5
        public async Task<IActionResult> Details(int? id)
        {
            if (id == null)
            {
                TempData["Error"] = "ID de servicio no especificado";
                return RedirectToAction(nameof(Index));
            }

            var servicio = await _servicioService.ObtenerPorIdAsync(id.Value);
            if (servicio == null)
            {
                TempData["Error"] = "Servicio no encontrado";
                return RedirectToAction(nameof(Index));
            }

            return View(servicio);
        }

        // POST: Servicios/Crear
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(Servicio servicio, List<int> insumosSeleccionados)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    TempData["Error"] = "Verifique los datos ingresados.";
                    return RedirectToAction(nameof(Index));
                }

                // Validar nombre único
                if (await _servicioService.ExisteNombreAsync(servicio.Nombre))
                {
                    TempData["Error"] = $"Ya existe un servicio con el nombre '{servicio.Nombre}'";
                    return RedirectToAction(nameof(Index));
                }

                // 1. Crear el servicio
                await _servicioService.CrearAsync(servicio);

                // 2. Asociar insumos
                if (insumosSeleccionados != null && insumosSeleccionados.Count > 0)
                    await _servicioService.AgregarInsumosAsync(servicio.Id_servicio, insumosSeleccionados);

                TempData["Success"] = "Servicio creado correctamente";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al crear el servicio: " + ex.Message;
                return RedirectToAction(nameof(Index));
            }
        }


        // POST: Servicios/Editar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(int Id_servicio, Servicio servicio, List<int> insumosSeleccionados)
        {
            if (Id_servicio != servicio.Id_servicio)
            {
                TempData["Error"] = "El ID del servicio no coincide";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                if (!ModelState.IsValid)
                {
                    TempData["Error"] = "Datos inválidos. Corrija e intente nuevamente.";
                    return RedirectToAction(nameof(Index));
                }

                if (await _servicioService.ExisteNombreAsync(servicio.Nombre, servicio.Id_servicio))
                {
                    TempData["Error"] = "Ya existe otro servicio con este nombre.";
                    return RedirectToAction(nameof(Index));
                }

                await _servicioService.ActualizarAsync(servicio);

                // Actualizar insumos asociados
                await _servicioService.ActualizarInsumosAsync(servicio.Id_servicio, insumosSeleccionados ?? new List<int>());

                TempData["Success"] = "Servicio actualizado correctamente";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al actualizar el servicio: " + ex.Message;
                return RedirectToAction(nameof(Index));
            }
        }


        // POST: Servicios/Eliminar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(int id)
        {
            try
            {
                var servicio = await _servicioService.ObtenerPorIdAsync(id);
                if (servicio == null)
                {
                    TempData["Error"] = "Servicio no encontrado";
                    return RedirectToAction(nameof(Index));
                }

                await _servicioService.EliminarAsync(id);
                TempData["Success"] = "Servicio eliminado exitosamente";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                TempData["Error"] = "Error al eliminar el servicio: " + ex.Message;
                return RedirectToAction(nameof(Index));
            }
        }

        // GET: Servicios/VerificarNombre (OPTIMIZADO)
        public async Task<JsonResult> VerificarNombre(string nombre, int id = 0)
        {
            try
            {
                var existe = await _servicioService.ExisteNombreAsync(nombre, id);
                return Json(new { existe = existe });
            }
            catch (Exception ex)
            {
                return Json(new { error = ex.Message });
            }
        }


        // Método para obtener los insumos registrados en el sistema
        [HttpGet]
        public async Task<JsonResult> ObtenerInsumosDisponibles()
        {
            var insumos = await _insumoService.ObtenerTodosAsync();
            return Json(insumos.Select(i => new {
                id = i.IdInsumo,
                nombre = i.Nombre
            }));
        }


        [HttpGet]
        public async Task<JsonResult> ObtenerInsumosDeServicio(int id)
        {
            var insumos = await _context.ServicioInsumo
                .Where(s => s.Id_Servicio == id)
                .Select(s => s.Id_Insumo)
                .ToListAsync();

            return Json(insumos);
        }



    }
}
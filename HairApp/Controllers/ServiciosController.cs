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
        private readonly TipoInsumoService _tipoInsumoService;

        // NOTA: VER SI QUITAR ESTO O NO
        private readonly ApplicationDbContext _context;

        public ServiciosController(ServicioService servicioService, TipoInsumoService tipoInsumoService, ApplicationDbContext context)
        {
            _servicioService = servicioService;
            _tipoInsumoService = tipoInsumoService;
            _context = context;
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
            // Los insumos de un servicio son tipos de insumo (catálogo)
            var tipos = await _tipoInsumoService.ObtenerActivosAsync();
            return Json(tipos.Select(t => new {
                id = t.IdTipoInsumo,
                nombre = string.IsNullOrWhiteSpace(t.Marca) ? t.Nombre : $"{t.Nombre} ({t.Marca})"
            }));
        }


        //[HttpGet]
        //public async Task<JsonResult> ObtenerInsumosDeServicio(int id)
        //{
        //    var insumos = await _insumoService.ObtenerTodosAsync();
        //    var servicios = await _servicioService.ObtenerTodosAsync();
        //    return Json(insumos.Select(i => new {
        //        .Where(s => s.Id_Servicio == id)
        //        .Select(s => s.Id_Insumo)
        //        .ToListAsync();
        //    }));    
        //}


        // En ServiciosController.cs

        [HttpGet]
        public async Task<JsonResult> ObtenerInsumosDeServicio(int id)
        {
            try
            {
                Console.WriteLine($"🔍 [CONTROLLER] Buscando insumos para servicio ID: {id}");

                // Validación básica del ID
                if (id <= 0)
                {
                    Console.WriteLine("❌ ID de servicio inválido");
                    return Json(new List<int>());
                }

                // Verificar que el servicio existe
                var servicioExiste = await _servicioService.ExisteAsync(id);
                if (!servicioExiste)
                {
                    Console.WriteLine($"❌ Servicio con ID {id} no existe en la base de datos");
                    return Json(new List<int>());
                }

                Console.WriteLine($"✅ Servicio {id} existe, procediendo a buscar insumos...");

                // Intentar obtener los insumos usando el nuevo método del servicio
                List<int> insumosIds;
                try
                {
                    insumosIds = await _servicioService.ObtenerIdsInsumosPorServicioAsync(id);
                    Console.WriteLine($"✅ Método del servicio ejecutado. Encontrados: {insumosIds?.Count ?? 0} insumos");
                }
                catch (Exception serviceEx)
                {
                    Console.WriteLine($"❌ ERROR en ServicioService: {serviceEx.Message}");
                    Console.WriteLine($"Stack Trace: {serviceEx.StackTrace}");

                    // Fallback: intentar con el contexto directamente
                    try
                    {
                        Console.WriteLine("🔄 Intentando fallback con contexto directo...");

                        // Verificar si la tabla existe usando una consulta simple
                        var tablaExiste = await _context.Database.CanConnectAsync();
                        Console.WriteLine($"📊 ¿Conexión a BD exitosa?: {tablaExiste}");

                        if (tablaExiste)
                        {
                            // Intentar contar registros en ServicioInsumo
                            var tieneRegistros = await _context.ServicioInsumo.AnyAsync();
                            Console.WriteLine($"📊 ¿Tabla ServicioInsumo tiene registros?: {tieneRegistros}");

                            insumosIds = await _context.ServicioInsumo
                                .Where(si => si.Id_Servicio == id)
                                .Select(si => si.Id_TipoInsumo)
                                .ToListAsync();
                        }
                        else
                        {
                            insumosIds = new List<int>();
                        }
                    }
                    catch (Exception fallbackEx)
                    {
                        Console.WriteLine($"❌ ERROR en fallback: {fallbackEx.Message}");
                        insumosIds = new List<int>();
                    }
                }

                // Asegurarnos de que no sea null
                insumosIds ??= new List<int>();

                Console.WriteLine($"🎯 Resultado final: {insumosIds.Count} insumos para servicio {id}");

                return Json(insumosIds);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"💥 ERROR CRÍTICO en ObtenerInsumosDeServicio: {ex.Message}");
                Console.WriteLine($"💥 Stack Trace: {ex.StackTrace}");

                // En caso de error crítico, retornar lista vacía para no romper el frontend
                return Json(new List<int>());
            }
        }



    }
}
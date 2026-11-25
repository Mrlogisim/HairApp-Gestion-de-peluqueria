using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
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
        private readonly EquipamientoService _equipamientoService;
        private readonly UserManager<Usuario>? _userManager;

        // NOTA: VER SI QUITAR ESTO O NO
        private readonly ApplicationDbContext _context;

        public ServiciosController(
            ServicioService servicioService,
            TipoInsumoService tipoInsumoService,
            EquipamientoService equipamientoService,
            ApplicationDbContext context,
            UserManager<Usuario>? userManager = null)
        {
            _servicioService = servicioService;
            _tipoInsumoService = tipoInsumoService;
            _equipamientoService = equipamientoService;
            _context = context;
            _userManager = userManager;
        }

        private int? ObtenerUsuarioIdActual()
        {
            if (_userManager == null) return null;
            var raw = _userManager.GetUserId(User);
            return int.TryParse(raw, out var id) && id > 0 ? id : null;
        }

        private string PrimerErrorModelState(string fallback) =>
            ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? fallback;

        // GET: Servicios (ACTUALIZADO con paginación y filtro por estado)
        public async Task<IActionResult> Index(
            string? search = null,
            string? estado = null,
            int pagina = 1,
            int cantidadPorPagina = 10)
        {
            try
            {
                var estadoActual = string.IsNullOrWhiteSpace(estado) ? EstadosRegistro.Activo : estado.Trim();
                var (servicios, totalCount, totalPages) = await _servicioService.ObtenerPaginadosAsync(
                    pagina, cantidadPorPagina, search, estadoActual);
                var (totalActivos, totalInactivos) = await _servicioService.ObtenerConteosEstadoAsync();

                var paginaValidada = pagina < 1 ? 1 : (pagina > totalPages && totalPages > 0 ? totalPages : pagina);

                ViewBag.PaginaActual = paginaValidada;
                ViewBag.TotalPaginas = totalPages;
                ViewBag.TotalRegistros = totalCount;
                ViewBag.CantidadPorPagina = cantidadPorPagina;
                ViewBag.Search = search;
                ViewBag.Estado = estadoActual;
                ViewBag.TotalActivos = totalActivos;
                ViewBag.TotalInactivos = totalInactivos;

                ViewBag.RegistroInicio = totalCount == 0 ? 0 : ((paginaValidada - 1) * cantidadPorPagina) + 1;
                ViewBag.RegistroFin = Math.Min(paginaValidada * cantidadPorPagina, totalCount);

                return View(servicios);
            }
            catch (Exception)
            {
                TempData["Error"] = "No se pudieron cargar los servicios.";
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
        public async Task<IActionResult> Crear(
            Servicio servicio,
            List<int>? insumosSeleccionados,
            List<ServicioEquipamientoInputVm>? equipamientosSeleccionados = null)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    TempData["Error"] = PrimerErrorModelState("Verifique los datos ingresados.");
                    return RedirectToAction(nameof(Index));
                }

                var res = await _servicioService.CrearConAsociacionesAsync(
                    servicio,
                    insumosSeleccionados,
                    equipamientosSeleccionados,
                    ObtenerUsuarioIdActual());

                TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
                return RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                TempData["Error"] = "No se pudo crear el servicio. Verifique los datos e intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }


        // POST: Servicios/Editar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(
            int Id_servicio,
            Servicio servicio,
            List<int>? insumosSeleccionados,
            List<ServicioEquipamientoInputVm>? equipamientosSeleccionados = null)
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
                    TempData["Error"] = PrimerErrorModelState("Datos inválidos. Corrija e intente nuevamente.");
                    return RedirectToAction(nameof(Index));
                }

                var res = await _servicioService.ActualizarConAsociacionesAsync(
                    servicio,
                    insumosSeleccionados,
                    equipamientosSeleccionados,
                    ObtenerUsuarioIdActual());

                TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
                return RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                TempData["Error"] = "No se pudo actualizar el servicio. Verifique los datos e intente nuevamente.";
                return RedirectToAction(nameof(Index));
            }
        }


        // POST: Servicios/Eliminar (baja lógica controlada)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(int id)
        {
            try
            {
                var res = await _servicioService.DesactivarAsync(id, ObtenerUsuarioIdActual());
                TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
                return RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                TempData["Error"] = "No se pudo dar de baja el servicio.";
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reactivar(int id)
        {
            try
            {
                var res = await _servicioService.ReactivarAsync(id, ObtenerUsuarioIdActual());
                TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
                return RedirectToAction(nameof(Index));
            }
            catch (Exception)
            {
                TempData["Error"] = "No se pudo reactivar el servicio.";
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

        [HttpGet]
        public async Task<JsonResult> ObtenerEquipamientosDisponibles(int? servicioId = null)
        {
            var equipamientos = await _equipamientoService.ObtenerActivosParaServiciosAsync(servicioId);
            return Json(equipamientos.Select(e => new
            {
                id = e.IdEquipamiento,
                nombre = e.Nombre,
                marca = e.Marca,
                nroSerie = e.NroSerie,
                cantidad = e.Cantidad,
                estado = e.Estado
            }));
        }

        [HttpGet]
        public async Task<JsonResult> ObtenerEquipamientosDeServicio(int id)
        {
            if (id <= 0 || !await _servicioService.ExisteAsync(id))
                return Json(Array.Empty<object>());

            var lista = await _servicioService.ObtenerEquipamientosDeServicioAsync(id);
            return Json(lista.Select(e => new
            {
                idEquipamiento = e.IdEquipamiento,
                nombre = e.Nombre,
                marca = e.Marca,
                nroSerie = e.NroSerie,
                estado = e.Estado,
                cantidadRequerida = e.CantidadRequerida
            }));
        }

        [HttpGet]
        public async Task<JsonResult> ObtenerDetalleAsociaciones(int id)
        {
            if (id <= 0 || !await _servicioService.ExisteAsync(id))
            {
                return Json(new
                {
                    insumos = Array.Empty<object>(),
                    equipamientos = Array.Empty<object>(),
                    promociones = Array.Empty<object>()
                });
            }

            var insumos = await _servicioService.ObtenerInsumosDetalleDeServicioAsync(id);
            var equipamientos = await _servicioService.ObtenerEquipamientosDeServicioAsync(id);
            var promociones = await _servicioService.ObtenerPromocionesDeServicioAsync(id);

            return Json(new
            {
                insumos = insumos.Select(i => new
                {
                    idTipoInsumo = i.IdTipoInsumo,
                    nombre = i.Nombre,
                    marca = i.Marca,
                    unidadMedida = i.UnidadMedida
                }),
                equipamientos = equipamientos.Select(e => new
                {
                    idEquipamiento = e.IdEquipamiento,
                    nombre = e.Nombre,
                    marca = e.Marca,
                    nroSerie = e.NroSerie,
                    estado = e.Estado,
                    cantidadRequerida = e.CantidadRequerida
                }),
                promociones = promociones.Select(p => new
                {
                    idPromocion = p.IdPromocion,
                    nombre = p.Nombre,
                    tipoDescuento = p.TipoDescuento,
                    valor = p.Valor,
                    fechaInicio = p.FechaInicio.ToString("dd/MM/yyyy"),
                    fechaFin = p.FechaFin.ToString("dd/MM/yyyy"),
                    estado = p.Estado,
                    cantidadServiciosCombo = p.CantidadServiciosCombo
                })
            });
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
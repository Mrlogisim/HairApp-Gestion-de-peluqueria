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
    public class InsumosController : Controller
    {
        private readonly TipoInsumoService _tipoInsumoService;
        private readonly InventarioService _inventarioService;
        private readonly UserManager<Usuario> _userManager;

        public InsumosController(
            TipoInsumoService tipoInsumoService,
            InventarioService inventarioService,
            UserManager<Usuario> userManager)
        {
            _tipoInsumoService = tipoInsumoService;
            _inventarioService = inventarioService;
            _userManager = userManager;
        }

        private int ObtenerUsuarioIdActual()
        {
            var raw = _userManager.GetUserId(User);
            return int.TryParse(raw, out var id) ? id : 0;
        }

        private string PrimerErrorModelState(string fallback) =>
            ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? fallback;

        // ==================================================================
        // 1. TIPOS DE INSUMO (Catálogo maestro)
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Index(
            string? search,
            string? estado = null,
            string? marca = null,
            string? unidadMedida = null,
            int pagina = 1,
            int cantidadPorPagina = 10)
        {
            var vm = await _tipoInsumoService.BuscarAsync(new TipoInsumoFiltroDto
            {
                Search = search,
                Estado = string.IsNullOrWhiteSpace(estado) ? EstadosRegistro.Activo : estado,
                Marca = marca,
                UnidadMedida = unidadMedida,
                Pagina = pagina,
                CantidadPorPagina = cantidadPorPagina
            });
            return View(vm);
        }

        [HttpGet]
        public async Task<IActionResult> DetalleTipo(int id)
        {
            var detalle = await _tipoInsumoService.ObtenerDetalleAsync(id);
            if (detalle == null)
                return NotFound(new { message = "Tipo de insumo no encontrado." });

            return Json(new
            {
                id = detalle.TipoInsumo.IdTipoInsumo,
                nombre = detalle.TipoInsumo.Nombre,
                marca = detalle.TipoInsumo.Marca ?? "Sin marca",
                unidadMedida = detalle.TipoInsumo.UnidadMedida,
                contenidoNeto = detalle.TipoInsumo.ContenidoNeto,
                stockMinimo = detalle.TipoInsumo.StockMinimo,
                estado = detalle.TipoInsumo.EstadoTipoInsumo,
                envasesCerrados = detalle.EnvasesCerrados,
                envasesAbiertos = detalle.EnvasesAbiertos,
                envasesDisponibles = detalle.EnvasesDisponibles,
                cantidadTotalRestante = detalle.CantidadTotalRestante,
                bajoStock = detalle.BajoStock,
                lotes = detalle.Lotes.Select(l => new
                {
                    idLote = l.IdLote,
                    nroLote = l.NroLote ?? $"#{l.IdLote}",
                    fechaIngreso = l.FechaIngreso.ToString("dd/MM/yyyy"),
                    fechaVencimiento = l.FechaVencimiento?.ToString("dd/MM/yyyy") ?? "Sin vencimiento",
                    cantidadEnvases = l.CantidadEnvases,
                    envasesActivos = l.EnvasesActivos,
                    costoUnitario = l.CostoUnitario,
                    proveedor = l.Proveedor ?? "N/D"
                })
            });
        }

        [HttpGet]
        public async Task<IActionResult> BuscarTiposJson(string? q)
        {
            var tipos = await _tipoInsumoService.ObtenerTodosAsync(q);
            return Json(tipos.Select(t => new
            {
                id = t.IdTipoInsumo,
                nombre = t.Nombre,
                marca = t.Marca,
                unidadMedida = t.UnidadMedida,
                contenidoNeto = t.ContenidoNeto,
                stockMinimo = t.StockMinimo
            }));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CrearTipoRapidoJson(TipoInsumo tipoInsumo)
        {
            if (!ModelState.IsValid)
            {
                return Json(new
                {
                    success = false,
                    message = PrimerErrorModelState("Por favor, complete todos los datos obligatorios correctamente.")
                });
            }

            var res = await _tipoInsumoService.CrearConAuditoriaAsync(tipoInsumo, ObtenerUsuarioIdActual());
            if (!res.Succeeded || res.Data == null)
            {
                return Json(new { success = false, message = res.Message });
            }

            return Json(new
            {
                success = true,
                message = res.Message,
                item = new
                {
                    id = res.Data.IdTipoInsumo,
                    nombre = res.Data.Nombre,
                    marca = res.Data.Marca,
                    unidadMedida = res.Data.UnidadMedida,
                    contenidoNeto = res.Data.ContenidoNeto
                }
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Crear(TipoInsumo tipoInsumo)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Por favor, complete todos los datos obligatorios correctamente.");
                return RedirectToAction(nameof(Index));
            }

            var res = await _tipoInsumoService.CrearConAuditoriaAsync(tipoInsumo, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Editar(TipoInsumo tipoInsumo)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Por favor, complete todos los datos obligatorios correctamente.");
                return RedirectToAction(nameof(Index));
            }

            var res = await _tipoInsumoService.ActualizarConAuditoriaAsync(tipoInsumo, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Eliminar(int id)
        {
            var res = await _tipoInsumoService.CambiarEstadoAsync(id, EstadosRegistro.Inactivo, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reactivar(int id)
        {
            var res = await _tipoInsumoService.CambiarEstadoAsync(id, EstadosRegistro.Activo, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Index));
        }

        // ==================================================================
        // 2. EXISTENCIAS CONSOLIDADAS
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Existencias(
            string? search,
            bool soloBajoStock = false,
            bool incluirInactivos = false)
        {
            ViewBag.Search = search;
            ViewBag.SoloBajoStock = soloBajoStock;
            ViewBag.IncluirInactivos = incluirInactivos;

            var existencias = await _inventarioService.ConsultarExistenciasAsync(search, soloBajoStock, incluirInactivos);
            return View(existencias);
        }

        // ==================================================================
        // 3. COMPRAS
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Compras(string? search, DateOnly? fechaDesde, DateOnly? fechaHasta)
        {
            ViewBag.Search = search;
            ViewBag.FechaDesde = fechaDesde?.ToString("yyyy-MM-dd");
            ViewBag.FechaHasta = fechaHasta?.ToString("yyyy-MM-dd");

            var compras = await _inventarioService.ConsultarComprasAsync(search, fechaDesde, fechaHasta);
            return View(compras);
        }

        [HttpGet]
        public async Task<IActionResult> DetalleCompra(int id)
        {
            var compra = await _inventarioService.ObtenerCompraPorIdAsync(id);
            if (compra == null)
            {
                TempData["Error"] = "Compra no encontrada.";
                return RedirectToAction(nameof(Compras));
            }
            return View(compra);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegistrarCompra(RegistrarCompraDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos de la compra.");
                return RedirectToAction(nameof(Compras));
            }

            var res = await _inventarioService.RegistrarCompraAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Compras));
        }

        // ==================================================================
        // 4. LOTES DE INSUMOS
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Lotes(
            string? search,
            int? idTipoInsumo,
            DateOnly? vencimientoDesde,
            DateOnly? vencimientoHasta,
            string? proveedor)
        {
            ViewBag.Search = search;
            ViewBag.IdTipoInsumo = idTipoInsumo;
            ViewBag.VencimientoDesde = vencimientoDesde?.ToString("yyyy-MM-dd");
            ViewBag.VencimientoHasta = vencimientoHasta?.ToString("yyyy-MM-dd");
            ViewBag.Proveedor = proveedor;
            ViewBag.TiposInsumo = await _tipoInsumoService.ObtenerActivosAsync();
            ViewBag.ComprasRecientes = (await _inventarioService.ConsultarComprasAsync()).Take(50).ToList();

            var lotes = await _inventarioService.BuscarLotesAsync(
                search, idTipoInsumo, vencimientoDesde, vencimientoHasta, proveedor);
            return View(lotes);
        }

        [HttpGet]
        public async Task<IActionResult> DetalleLote(int id)
        {
            var lote = await _inventarioService.ObtenerLotePorIdAsync(id);
            if (lote == null)
            {
                TempData["Error"] = "Lote no encontrado.";
                return RedirectToAction(nameof(Lotes));
            }
            return View(lote);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegistrarLote(RegistrarLoteDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos obligatorios del lote y la compra.");
                return RedirectToAction(nameof(Lotes));
            }

            var res = await _inventarioService.RegistrarIngresoLoteAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;

            if (res.Succeeded && res.Data != null)
                return RedirectToAction(nameof(DetalleLote), new { id = res.Data.IdLote });

            return RedirectToAction(nameof(Lotes));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ModificarLote(ModificarLoteDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos del lote.");
                return RedirectToAction(nameof(Lotes));
            }

            var res = await _inventarioService.ModificarLoteAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Lotes));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DarDeBajaLote(int idLote, string motivo)
        {
            var res = await _inventarioService.DarDeBajaLoteAsync(idLote, motivo, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Lotes));
        }

        // ==================================================================
        // 5. INSUMOS FÍSICOS INDIVIDUALES
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Unidades(
            string? search,
            int? idTipoInsumo,
            int? idLote,
            string? estado,
            bool soloSinStock = false,
            bool soloPorVencer = false)
        {
            ViewBag.Search = search;
            ViewBag.IdTipoInsumo = idTipoInsumo;
            ViewBag.IdLote = idLote;
            ViewBag.Estado = estado;
            ViewBag.SoloSinStock = soloSinStock;
            ViewBag.SoloPorVencer = soloPorVencer;
            ViewBag.TiposInsumo = await _tipoInsumoService.ObtenerActivosAsync();

            var insumos = await _inventarioService.BuscarInsumosAsync(
                search, idTipoInsumo, idLote, estado, soloSinStock, soloPorVencer);
            return View(insumos);
        }

        [HttpGet]
        public async Task<IActionResult> DetalleInsumo(int id)
        {
            var insumo = await _inventarioService.ObtenerInsumoPorIdAsync(id);
            if (insumo == null)
            {
                TempData["Error"] = "Insumo no encontrado.";
                return RedirectToAction(nameof(Unidades));
            }
            return View(insumo);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DarAltaIndividual(AltaInsumoIndividualDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Por favor, complete todos los campos obligatorios con valores válidos.");
                return RedirectToAction(nameof(Unidades));
            }

            var res = await _inventarioService.DarAltaInsumoIndividualAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Unidades));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AbrirInsumo(int idInsumo, DateOnly? fechaApertura)
        {
            var res = await _inventarioService.AbrirInsumoAsync(idInsumo, fechaApertura, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Unidades));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ModificarInsumo(ModificarInsumoDto dto)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos del insumo.");
                return RedirectToAction(nameof(Unidades));
            }

            var res = await _inventarioService.ModificarInsumoAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Unidades));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DarDeBajaInsumo(int idInsumo, string motivo)
        {
            var res = await _inventarioService.DarDeBajaInsumoAsync(idInsumo, motivo, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirectToAction(nameof(Unidades));
        }

        [HttpGet]
        public async Task<IActionResult> ServiciosAsociadosTipo(int idTipoInsumo)
        {
            var servicios = await _inventarioService.ObtenerServiciosAsociadosATipoAsync(idTipoInsumo);
            return Json(new { servicios });
        }

        // ==================================================================
        // 6. MOVIMIENTOS DE INVENTARIO
        // ==================================================================
        [HttpGet]
        public async Task<IActionResult> Movimientos(
            int? idInsumo,
            int? idTipoInsumo,
            string? tipoMovimiento,
            DateOnly? fechaDesde,
            DateOnly? fechaHasta,
            string? search)
        {
            ViewBag.IdInsumo = idInsumo;
            ViewBag.IdTipoInsumo = idTipoInsumo;
            ViewBag.TipoMovimiento = tipoMovimiento;
            ViewBag.FechaDesde = fechaDesde?.ToString("yyyy-MM-dd");
            ViewBag.FechaHasta = fechaHasta?.ToString("yyyy-MM-dd");
            ViewBag.Search = search;
            ViewBag.TiposInsumo = await _tipoInsumoService.ObtenerActivosAsync();
            ViewBag.InsumosActivos = (await _inventarioService.BuscarInsumosAsync())
                .Where(i => i.Estado != EstadosInsumo.Inactivo)
                .ToList();

            var movimientos = await _inventarioService.ConsultarMovimientosAsync(
                idInsumo, idTipoInsumo, tipoMovimiento, fechaDesde, fechaHasta, search);
            return View(movimientos);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RegistrarMovimiento(RegistrarMovimientoDto dto, string? returnAction = null)
        {
            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verifique los datos del movimiento.");
                return RedirigirMovimiento(returnAction, dto.IdInsumo);
            }

            var res = await _inventarioService.RegistrarMovimientoAsync(dto, ObtenerUsuarioIdActual());
            TempData[res.Succeeded ? "Success" : "Error"] = res.Message;
            return RedirigirMovimiento(returnAction, dto.IdInsumo);
        }

        private IActionResult RedirigirMovimiento(string? returnAction, int idInsumo) => returnAction switch
        {
            nameof(Unidades) => RedirectToAction(nameof(Unidades)),
            nameof(DetalleInsumo) => RedirectToAction(nameof(DetalleInsumo), new { id = idInsumo }),
            _ => RedirectToAction(nameof(Movimientos))
        };
    }
}

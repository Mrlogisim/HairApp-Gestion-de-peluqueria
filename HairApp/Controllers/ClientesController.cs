using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace HairApp.Controllers
{
    [Authorize(Policy = PoliticasClientes.PolicyGestionClientes)]
    public class ClientesController : Controller
    {
        private readonly ClienteService _clienteService;
        private readonly UserManager<Usuario> _userManager;

        public ClientesController(ClienteService clienteService, UserManager<Usuario> userManager)
        {
            _clienteService = clienteService;
            _userManager = userManager;
        }

        private int? ObtenerUsuarioIdActual()
        {
            var raw = _userManager.GetUserId(User);
            return int.TryParse(raw, out var id) && id > 0 ? id : null;
        }

        private IActionResult RedirigirLocalOIndex(string? returnUrl)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction(nameof(Index));
        }

        private string? SanitizarReturnUrl(string? returnUrl) =>
            !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : null;

        private string PrimerErrorModelState(string fallback) =>
            ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)) ?? fallback;

        // GET: Clientes
        [HttpGet]
        public async Task<IActionResult> Index([FromQuery] ClienteFiltroDto? filtro)
        {
            var vm = await _clienteService.BuscarAdminAsync(filtro);
            return View(vm);
        }

        // GET: Clientes/Details/5
        [HttpGet]
        public async Task<IActionResult> Details(
            int? id,
            string? estadoTurno = "todos",
            int paginaHistorial = 1,
            int tamPaginaHistorial = 10,
            string? returnUrl = null)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de cliente no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var userId = ObtenerUsuarioIdActual();
            var detalle = await _clienteService.ObtenerDetalleAdminAsync(
                id.Value,
                estadoTurno,
                paginaHistorial,
                tamPaginaHistorial,
                userId,
                registrarAuditoria: true);

            if (detalle == null)
                return NotFound();

            ViewBag.ReturnUrl = SanitizarReturnUrl(returnUrl);
            return View(detalle);
        }

        // GET: Clientes/Create
        [HttpGet]
        public IActionResult Create(string? returnUrl = null)
        {
            ViewBag.ReturnUrl = SanitizarReturnUrl(returnUrl);
            ViewBag.CoincidenciasTelefono = new List<ClienteTelefonoCoincidenciaVm>();
            ViewBag.RequiereConfirmacionTelefono = false;
            return View(new ClienteCrearDto());
        }

        // POST: Clientes/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ClienteCrearDto dto, string? returnUrl = null)
        {
            var userId = ObtenerUsuarioIdActual();
            if (!userId.HasValue)
                return Forbid();

            ViewBag.ReturnUrl = SanitizarReturnUrl(returnUrl);
            ViewBag.CoincidenciasTelefono = new List<ClienteTelefonoCoincidenciaVm>();
            ViewBag.RequiereConfirmacionTelefono = false;

            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verificá los datos ingresados del cliente.");
                return View(dto);
            }

            var res = await _clienteService.CrearAdministrativoAsync(dto, userId.Value);
            if (!res.Succeeded || res.Data == null)
            {
                if (res.RequiereConfirmacionTelefono)
                {
                    ViewBag.CoincidenciasTelefono = res.CoincidenciasTelefono;
                    ViewBag.RequiereConfirmacionTelefono = true;
                }

                var key = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(key, res.Message);
                return View(dto);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = res.Data.Id, returnUrl = SanitizarReturnUrl(returnUrl) });
        }

        // GET: Clientes/Edit/5
        [HttpGet]
        public async Task<IActionResult> Edit(int? id, string? returnUrl = null)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de cliente no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var meta = await _clienteService.PrepararEdicionAsync(id.Value);
            if (meta == null)
                return NotFound();

            ViewBag.ReturnUrl = SanitizarReturnUrl(returnUrl);
            ViewBag.EditMeta = meta;
            return View(meta.Formulario);
        }

        // POST: Clientes/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ClienteEditarDto dto, string? returnUrl = null)
        {
            if (id != dto.Id)
                return NotFound();

            var userId = ObtenerUsuarioIdActual();
            if (!userId.HasValue)
                return Forbid();

            var meta = await _clienteService.PrepararEdicionAsync(id);
            if (meta == null)
                return NotFound();

            ViewBag.ReturnUrl = SanitizarReturnUrl(returnUrl);
            ViewBag.EditMeta = meta;

            // Protección explícita para clientes con cuenta web: nunca modificar email de login desde edición administrativa
            if (meta.TieneCuentaWeb)
            {
                dto.Email = meta.EmailCuentaWeb;
                ModelState.Remove(nameof(ClienteEditarDto.Email));
            }

            if (!ModelState.IsValid)
            {
                TempData["Error"] = PrimerErrorModelState("Verificá los datos modificados del cliente.");
                return View(dto);
            }

            var res = await _clienteService.ModificarAdministrativoAsync(dto, userId.Value);
            if (!res.Succeeded)
            {
                if (res.RequiereConfirmacionTelefono)
                {
                    meta.CoincidenciasTelefono = res.CoincidenciasTelefono;
                    meta.RequiereConfirmacionTelefono = true;
                }

                var key = res.FieldErrors.Keys.FirstOrDefault() ?? string.Empty;
                ModelState.AddModelError(key, res.Message);
                return View(dto);
            }

            TempData["Success"] = res.Message;
            return RedirectToAction(nameof(Details), new { id = dto.Id, returnUrl = SanitizarReturnUrl(returnUrl) });
        }

        // POST: Clientes/DarDeBaja/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DarDeBaja(int id, string? returnUrl = null)
        {
            var userId = ObtenerUsuarioIdActual();
            if (!userId.HasValue)
                return Forbid();

            var res = await _clienteService.DarDeBajaAdministrativoAsync(id, userId.Value);
            if (!res.Succeeded)
            {
                TempData["Error"] = res.Message;
                if (res.TurnosBloqueantes.Count > 0)
                    return RedirectToAction(nameof(Details), new { id, returnUrl = SanitizarReturnUrl(returnUrl) });

                return RedirigirLocalOIndex(returnUrl);
            }

            TempData["Success"] = res.Message;
            return RedirigirLocalOIndex(returnUrl);
        }

        // POST: Clientes/Reactivar/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reactivar(int id, string? returnUrl = null)
        {
            var userId = ObtenerUsuarioIdActual();
            if (!userId.HasValue)
                return Forbid();

            var res = await _clienteService.ReactivarAdministrativoAsync(id, userId.Value);
            if (!res.Succeeded)
                TempData["Error"] = res.Message;
            else
                TempData["Success"] = res.Message;

            return RedirigirLocalOIndex(returnUrl);
        }

        // GET: Clientes/Delete/5 (compatibilidad controlada: pantalla de baja lógica)
        [HttpGet]
        public async Task<IActionResult> Delete(int? id, string? returnUrl = null)
        {
            if (id == null || id.Value <= 0)
            {
                TempData["Error"] = "Identificador de cliente no especificado.";
                return RedirectToAction(nameof(Index));
            }

            var resumen = await _clienteService.ObtenerResumenBajaAsync(id.Value);
            if (resumen == null)
                return NotFound();

            ViewBag.ReturnUrl = SanitizarReturnUrl(returnUrl);
            return View(resumen);
        }

        // POST: Clientes/Delete/5 (compatibilidad controlada: ejecuta baja lógica, nunca DELETE físico)
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id, string? returnUrl = null)
        {
            var userId = ObtenerUsuarioIdActual();
            if (!userId.HasValue)
                return Forbid();

            var res = await _clienteService.DarDeBajaAdministrativoAsync(id, userId.Value);
            if (!res.Succeeded)
            {
                var resumen = await _clienteService.ObtenerResumenBajaAsync(id);
                if (resumen == null)
                    return NotFound();

                ViewBag.ReturnUrl = SanitizarReturnUrl(returnUrl);
                ModelState.AddModelError(string.Empty, res.Message);
                return View("Delete", resumen);
            }

            TempData["Success"] = res.Message;
            return RedirigirLocalOIndex(returnUrl);
        }

        // GET: Clientes/VerificarTelefono
        [HttpGet]
        public async Task<JsonResult> VerificarTelefono(string? telefono, int? excluirId = null)
        {
            var coincidencias = await _clienteService.VerificarCoincidenciasTelefonoAsync(telefono, excluirId);
            return Json(new
            {
                hayCoincidencia = coincidencias.Count > 0,
                coincidencias
            });
        }

        // GET: Clientes/ResumenBaja/5
        [HttpGet]
        public async Task<IActionResult> ResumenBaja(int id)
        {
            var resumen = await _clienteService.ObtenerResumenBajaAsync(id);
            if (resumen == null)
                return NotFound();

            return Json(new
            {
                idCliente = resumen.IdCliente,
                nombreCompleto = resumen.NombreCompleto,
                estado = resumen.Estado,
                tieneCuentaWeb = resumen.TieneCuentaWeb,
                puedeDarseDeBaja = resumen.PuedeDarseDeBaja,
                turnosPendientesBloqueantes = resumen.TurnosPendientesBloqueantes
            });
        }
    }
}

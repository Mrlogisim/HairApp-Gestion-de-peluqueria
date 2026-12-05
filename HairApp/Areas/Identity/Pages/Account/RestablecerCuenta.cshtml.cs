#nullable disable
using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class RestablecerCuentaModel : PageModel
    {
        private readonly AutogestionCuentaService _cuentaService;
        private readonly CuentaClienteAuditoriaService _cuentaAuditoria;
        private readonly SignInManager<Usuario> _signInManager;
        private readonly ApplicationDbContext _context;

        public RestablecerCuentaModel(
            AutogestionCuentaService cuentaService,
            CuentaClienteAuditoriaService cuentaAuditoria,
            SignInManager<Usuario> signInManager,
            ApplicationDbContext context)
        {
            _cuentaService = cuentaService;
            _cuentaAuditoria = cuentaAuditoria;
            _signInManager = signInManager;
            _context = context;
        }

        [BindProperty]
        public string Token { get; set; }

        [BindProperty]
        public string ReturnUrl { get; set; }

        public bool TokenValido { get; set; }
        public string NombreCliente { get; set; }
        public DateOnly? FechaLimiteRestablecimiento { get; set; }
        public int DiasPlazo { get; set; }
        public string MensajeError { get; set; }

        public async Task<IActionResult> OnGetAsync(string token, string returnUrl = null)
        {
            ReturnUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : "/Autogestion";

            var data = _cuentaService.ValidarTokenRestablecimiento(token);
            if (data == null)
            {
                TokenValido = false;
                MensajeError = "La solicitud de restablecimiento expiró o no es válida. Iniciá sesión nuevamente.";
                return Page();
            }

            var cliente = await _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.IdUsuario == data.UserId);

            if (cliente?.Usuario == null || !string.Equals(cliente.Usuario.SecurityStamp, data.SecurityStamp, StringComparison.Ordinal))
            {
                TokenValido = false;
                MensajeError = "No fue posible validar la elegibilidad de la cuenta.";
                return Page();
            }

            var elig = await _cuentaAuditoria.EvaluarElegibilidadRestablecimientoAsync(data.UserId, cliente.Id);
            if (!elig.Elegible)
            {
                TokenValido = false;
                MensajeError = elig.MotivoRechazo;
                return Page();
            }

            Token = token;
            TokenValido = true;
            NombreCliente = $"{cliente.Usuario.Nombre} {cliente.Usuario.Apellido}".Trim();
            DiasPlazo = elig.DiasRestablecimientoAplicados;
            if (elig.FechaLimiteUtc.HasValue)
            {
                FechaLimiteRestablecimiento = DateOnly.FromDateTime(
                    AgendaPeluqueroService.ConvertirUtcASalonLocal(elig.FechaLimiteUtc.Value));
            }
            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            var dest = !string.IsNullOrWhiteSpace(ReturnUrl) && Url.IsLocalUrl(ReturnUrl)
                ? ReturnUrl
                : "/Autogestion";

            var res = await _cuentaService.EjecutarRestablecimientoVoluntarioAsync(Token);
            if (!res.Succeeded || res.Data == null)
            {
                TokenValido = false;
                MensajeError = res.Message;
                return Page();
            }

            var u = res.Data;
            if (!u.EmailConfirmed)
            {
                TempData["ErrorMessage"] = "Tu cuenta fue reactivada, pero debés confirmar tu correo electrónico antes de ingresar.";
                return RedirectToPage("./Login");
            }

            await _signInManager.SignInAsync(u, isPersistent: false);
            return LocalRedirect(dest.StartsWith("/Autogestion", StringComparison.OrdinalIgnoreCase) ? dest : "/Autogestion");
        }
    }
}

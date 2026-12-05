#nullable disable
using System.ComponentModel.DataAnnotations;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HairApp.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class ForgotPasswordModel : PageModel
    {
        private readonly AutogestionCuentaService _cuentaService;

        public ForgotPasswordModel(AutogestionCuentaService cuentaService)
        {
            _cuentaService = cuentaService;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public class InputModel
        {
            [Required(ErrorMessage = "Ingresá tu correo electrónico.")]
            [EmailAddress(ErrorMessage = "Ingresá un correo electrónico válido.")]
            public string Email { get; set; }
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
                return Page();

            var res = await _cuentaService.SolicitarRecuperacionContrasenaAsync(
                Input.Email,
                encodedToken => Url.Page(
                    "/Account/ResetPassword",
                    pageHandler: null,
                    values: new { area = "Identity", code = encodedToken },
                    protocol: Request.Scheme) ?? string.Empty);

            if (!res.Configurado)
            {
                ModelState.AddModelError(string.Empty, res.MensajeError ?? "El proveedor SMTP no está configurado para enviar correos de recuperación.");
                return Page();
            }

            return RedirectToPage("./ForgotPasswordConfirmation");
        }
    }
}

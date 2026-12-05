#nullable disable
using System.ComponentModel.DataAnnotations;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HairApp.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class ResendEmailConfirmationModel : PageModel
    {
        private readonly AutogestionCuentaService _cuentaService;

        public ResendEmailConfirmationModel(AutogestionCuentaService cuentaService)
        {
            _cuentaService = cuentaService;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public bool Procesado { get; set; }
        public string MensajeResultado { get; set; }
        public bool SmtpNoConfigurado { get; set; }

        public class InputModel
        {
            [Required(ErrorMessage = "Ingresá tu correo electrónico.")]
            [EmailAddress(ErrorMessage = "Ingresá un correo electrónico válido.")]
            public string Email { get; set; }
        }

        public void OnGet() { }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
                return Page();

            var res = await _cuentaService.ReenviarConfirmacionCorreoAsync(
                Input.Email,
                (userId, encodedToken) => Url.Page(
                    "/Account/ConfirmEmail",
                    pageHandler: null,
                    values: new { area = "Identity", userId, code = encodedToken },
                    protocol: Request.Scheme) ?? string.Empty);

            Procesado = true;
            if (!res.Configurado)
            {
                SmtpNoConfigurado = true;
                MensajeResultado = res.MensajeError ?? "El servicio SMTP no se encuentra configurado.";
            }
            else
            {
                // Respuesta genérica sin revelar si el correo existe
                MensajeResultado = "Si existe una cuenta pendiente de confirmación asociada a ese correo, se envió el enlace de verificación.";
            }

            return Page();
        }
    }
}

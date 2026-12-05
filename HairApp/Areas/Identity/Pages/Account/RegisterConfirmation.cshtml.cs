#nullable disable
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HairApp.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class RegisterConfirmationModel : PageModel
    {
        public string Email { get; set; }
        public bool CorreoEnviado { get; set; }
        public bool SmtpConfigurado { get; set; }
        public string Mensaje { get; set; }

        public IActionResult OnGet(string email, string returnUrl = null)
        {
            if (string.IsNullOrWhiteSpace(email))
                return RedirectToPage("./Login");

            Email = email;
            CorreoEnviado = TempData["RegistroCorreoEnviado"] as bool? ?? false;
            SmtpConfigurado = TempData["RegistroSmtpConfigurado"] as bool? ?? false;
            Mensaje = TempData["RegistroMensaje"] as string
                ?? "Revisá tu correo electrónico para confirmar la cuenta antes de iniciar sesión.";

            return Page();
        }
    }
}

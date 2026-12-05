#nullable disable
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HairApp.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class ConfirmEmailModel : PageModel
    {
        private readonly AutogestionCuentaService _cuentaService;

        public ConfirmEmailModel(AutogestionCuentaService cuentaService)
        {
            _cuentaService = cuentaService;
        }

        public bool Confirmado { get; set; }
        public string Mensaje { get; set; }

        public async Task<IActionResult> OnGetAsync(string userId, string code)
        {
            if (!int.TryParse(userId, out var id) || string.IsNullOrWhiteSpace(code))
            {
                Confirmado = false;
                Mensaje = "El enlace de confirmación no es válido.";
                return Page();
            }

            var res = await _cuentaService.ConfirmarCorreoAsync(id, code);
            Confirmado = res.Succeeded;
            Mensaje = res.Message;
            return Page();
        }
    }
}

#nullable disable
using System.ComponentModel.DataAnnotations;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HairApp.Areas.Identity.Pages.Account
{
    [AllowAnonymous]
    public class ResetPasswordModel : PageModel
    {
        private readonly AutogestionCuentaService _cuentaService;

        public ResetPasswordModel(AutogestionCuentaService cuentaService)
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

            [Required(ErrorMessage = "Ingresá la nueva contraseña.")]
            [StringLength(100, ErrorMessage = "La contraseña debe tener al menos {2} caracteres.", MinimumLength = 6)]
            [DataType(DataType.Password)]
            public string Password { get; set; }

            [DataType(DataType.Password)]
            [Compare("Password", ErrorMessage = "Las contraseñas no coinciden.")]
            public string ConfirmPassword { get; set; }

            [Required]
            public string Code { get; set; }
        }

        public IActionResult OnGet(string code = null)
        {
            if (string.IsNullOrWhiteSpace(code))
                return BadRequest("Se requiere un token válido para restablecer la contraseña.");

            Input = new InputModel { Code = code };
            return Page();
        }

        public async Task<IActionResult> OnPostAsync()
        {
            if (!ModelState.IsValid)
                return Page();

            var res = await _cuentaService.RestablecerContrasenaPorTokenAsync(Input.Email, Input.Code, Input.Password);
            if (!res.Succeeded)
            {
                ModelState.AddModelError(string.Empty, res.Message);
                return Page();
            }

            return RedirectToPage("./ResetPasswordConfirmation");
        }
    }
}

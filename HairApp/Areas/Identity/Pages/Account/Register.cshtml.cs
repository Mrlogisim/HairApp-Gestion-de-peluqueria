// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace HairApp.Areas.Identity.Pages.Account
{
    public class RegisterModel : PageModel
    {
        private readonly SignInManager<Usuario> _signInManager;
        private readonly AutogestionCuentaService _cuentaService;

        public RegisterModel(
            SignInManager<Usuario> signInManager,
            AutogestionCuentaService cuentaService)
        {
            _signInManager = signInManager;
            _cuentaService = cuentaService;
        }

        [BindProperty]
        public InputModel Input { get; set; }

        public string ReturnUrl { get; set; }

        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        public bool RegistroPublicoHabilitado => true;

        public class InputModel
        {
            [Required(ErrorMessage = "Ingresá tu nombre.")]
            [StringLength(100, ErrorMessage = "El nombre no puede superar los 100 caracteres.")]
            [Display(Name = "Nombre")]
            public string Nombre { get; set; }

            [Required(ErrorMessage = "Ingresá tu apellido.")]
            [StringLength(100, ErrorMessage = "El apellido no puede superar los 100 caracteres.")]
            [Display(Name = "Apellido")]
            public string Apellido { get; set; }

            [Required(ErrorMessage = "Ingresá tu DNI.")]
            [StringLength(20, MinimumLength = 6, ErrorMessage = "El DNI debe tener entre 6 y 20 caracteres.")]
            [Display(Name = "DNI")]
            public string Dni { get; set; }

            [Required(ErrorMessage = "Ingresá tu teléfono.")]
            [StringLength(30, MinimumLength = 6, ErrorMessage = "El teléfono debe tener entre 6 y 30 caracteres.")]
            [Display(Name = "Teléfono")]
            public string Telefono { get; set; }

            [Required(ErrorMessage = "Ingresá tu fecha de nacimiento.")]
            [DataType(DataType.Date)]
            [Display(Name = "Fecha de nacimiento")]
            public DateOnly FechaNacimiento { get; set; } = new DateOnly(1995, 1, 1);

            [Required(ErrorMessage = "Ingresá tu correo electrónico.")]
            [EmailAddress(ErrorMessage = "Ingresá un correo electrónico válido.")]
            [Display(Name = "Correo electrónico")]
            public string Email { get; set; }

            [Required(ErrorMessage = "Ingresá una contraseña.")]
            [StringLength(100, ErrorMessage = "La contraseña debe tener al menos {2} caracteres.", MinimumLength = 6)]
            [DataType(DataType.Password)]
            [Display(Name = "Contraseña")]
            public string Password { get; set; }

            [Required(ErrorMessage = "Confirmá tu contraseña.")]
            [DataType(DataType.Password)]
            [Display(Name = "Confirmar contraseña")]
            [Compare("Password", ErrorMessage = "Las contraseñas no coinciden.")]
            public string ConfirmPassword { get; set; }
        }

        public async Task OnGetAsync(string returnUrl = null)
        {
            var raiz = Url.Content("~/");
            ReturnUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : raiz;
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            var raiz = Url.Content("~/");
            ReturnUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : raiz;
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            if (!ModelState.IsValid)
                return Page();

            var res = await _cuentaService.RegistrarClienteWebAsync(
                new RegistroClienteDto
                {
                    Nombre = Input.Nombre,
                    Apellido = Input.Apellido,
                    Dni = Input.Dni,
                    Telefono = Input.Telefono,
                    FechaNacimiento = Input.FechaNacimiento,
                    Email = Input.Email,
                    Password = Input.Password,
                    ConfirmPassword = Input.ConfirmPassword
                },
                (userId, encodedToken) => Url.Page(
                    "/Account/ConfirmEmail",
                    pageHandler: null,
                    values: new { area = "Identity", userId, code = encodedToken, returnUrl = ReturnUrl },
                    protocol: Request.Scheme) ?? string.Empty);

            if (!res.Succeeded)
            {
                var key = string.IsNullOrWhiteSpace(res.CampoError) ? string.Empty : $"Input.{res.CampoError}";
                ModelState.AddModelError(key, res.Message);
                return Page();
            }

            TempData["RegistroCorreoEnviado"] = res.CorreoConfirmacionEnviado;
            TempData["RegistroSmtpConfigurado"] = res.SmtpConfigurado;
            TempData["RegistroMensaje"] = res.Message;
            return RedirectToPage("./RegisterConfirmation", new { email = res.EmailNormalizado, returnUrl = ReturnUrl });
        }
    }
}

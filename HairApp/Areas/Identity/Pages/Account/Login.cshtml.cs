// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HairApp.Areas.Identity.Pages.Account
{
    public class LoginModel : PageModel
    {
        private readonly SignInManager<Usuario> _signInManager;
        private readonly ILogger<LoginModel> _logger;

        public LoginModel(SignInManager<Usuario> signInManager, ILogger<LoginModel> logger)
        {
            _signInManager = signInManager;
            _logger = logger;
        }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [BindProperty]
        public InputModel Input { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public string ReturnUrl { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [TempData]
        public string ErrorMessage { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public class InputModel
        {
            /// <summary>
            ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
            ///     directly from your code. This API may change or be removed in future releases.
            /// </summary>
            [Required(ErrorMessage = "Ingresá tu correo electrónico.")]
            [EmailAddress(ErrorMessage = "Ingresá un correo electrónico válido.")]
            [Display(Name = "Correo electrónico")]
            public string Email { get; set; }

            /// <summary>
            ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
            ///     directly from your code. This API may change or be removed in future releases.
            /// </summary>
            [Required(ErrorMessage = "Ingresá tu contraseña.")]
            [DataType(DataType.Password)]
            [Display(Name = "Contraseña")]
            public string Password { get; set; }

            /// <summary>
            ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
            ///     directly from your code. This API may change or be removed in future releases.
            /// </summary>
            [Display(Name = "Recordar sesión")]
            public bool RememberMe { get; set; }
        }

        public async Task OnGetAsync(string returnUrl = null)
        {
            if (!string.IsNullOrEmpty(ErrorMessage))
            {
                ModelState.AddModelError(string.Empty, ErrorMessage);
            }

            returnUrl ??= Url.Content("~/");

            // Clear the existing external cookie to ensure a clean login process
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            ReturnUrl = returnUrl;
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");

            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            if (ModelState.IsValid)
            {
                var db = HttpContext?.RequestServices.GetService<ApplicationDbContext>();
                var auditoria = HttpContext?.RequestServices.GetService<AuditoriaService>();
                var emailNorm = Input.Email?.Trim().ToUpperInvariant();

                Usuario usuario = null;
                bool esPeluquero = false;
                bool esCliente = false;
                if (db != null && !string.IsNullOrEmpty(emailNorm))
                {
                    usuario = await db.Usuarios
                        .AsNoTracking()
                        .Include(u => u.Rol)
                        .FirstOrDefaultAsync(u =>
                            u.NormalizedEmail == emailNorm ||
                            u.NormalizedUserName == emailNorm);

                    if (usuario != null)
                    {
                        var rolEsPeluquero = string.Equals(usuario.Rol?.Name, NombresRol.Peluquero, StringComparison.OrdinalIgnoreCase);
                        var tienePerfilPeluquero = await db.Peluqueros.AsNoTracking().AnyAsync(p => p.IdUsuario == usuario.Id);
                        esPeluquero = rolEsPeluquero || tienePerfilPeluquero;

                        var rolEsCliente = string.Equals(usuario.Rol?.Name, NombresRol.Cliente, StringComparison.OrdinalIgnoreCase);
                        var tienePerfilCliente = await db.Clientes.AsNoTracking().AnyAsync(c => c.IdUsuario == usuario.Id);
                        esCliente = rolEsCliente || tienePerfilCliente;
                    }
                }

                // Bloqueo en Login para cuentas web inactivas de Peluquero o Cliente.
                if ((esPeluquero || esCliente) &&
                    usuario != null &&
                    !string.IsNullOrEmpty(usuario.PasswordHash) &&
                    !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                {
                    var entidadBloqueada = esPeluquero ? "Peluquero" : "Cliente";

                    if (auditoria != null)
                    {
                        await auditoria.RegistrarAsync(
                            usuario.Id,
                            "InicioSesion",
                            entidadBloqueada,
                            ResultadosAuditoria.Error,
                            $"Inicio de sesión bloqueado por cuenta inactiva ({entidadBloqueada}, Usuario #{usuario.Id}).");
                    }
                    ModelState.AddModelError(string.Empty, "Su cuenta se encuentra inactiva. Comuníquese con el administrador.");
                    return Page();
                }

                // This doesn't count login failures towards account lockout
                // To enable password failures to trigger account lockout, set lockoutOnFailure: true
                var loginUserName = usuario?.UserName ?? Input.Email.Trim();
                var result = await _signInManager.PasswordSignInAsync(loginUserName, Input.Password, Input.RememberMe, lockoutOnFailure: false);
                if (result.Succeeded)
                {
                    _logger.LogInformation("User logged in.");
                    if (esPeluquero && usuario != null)
                    {
                        if (auditoria != null)
                        {
                            await auditoria.RegistrarAsync(
                                usuario.Id,
                                "InicioSesion",
                                "Peluquero",
                                ResultadosAuditoria.Exito,
                                $"Inicio de sesión de peluquero (Usuario #{usuario.Id}).");
                        }

                        var esRaiz = string.IsNullOrWhiteSpace(returnUrl) ||
                                     returnUrl == "/" ||
                                     returnUrl == "~/" ||
                                     string.Equals(returnUrl, Url.Content("~/"), StringComparison.OrdinalIgnoreCase);
                        if (esRaiz)
                        {
                            return LocalRedirect("/Peluqueros/MiPerfil");
                        }
                    }

                    return LocalRedirect(returnUrl);
                }
                if (result.RequiresTwoFactor)
                {
                    return RedirectToPage("./LoginWith2fa", new { ReturnUrl = returnUrl, RememberMe = Input.RememberMe });
                }
                if (result.IsLockedOut)
                {
                    _logger.LogWarning("User account locked out.");
                    if (esPeluquero && usuario != null)
                    {
                        if (auditoria != null)
                        {
                            await auditoria.RegistrarAsync(
                                usuario.Id,
                                "InicioSesion",
                                "Peluquero",
                                ResultadosAuditoria.Error,
                                $"Cuenta bloqueada para peluquero (Usuario #{usuario.Id}).");
                        }
                        ModelState.AddModelError(string.Empty, "Su cuenta se encuentra inhabilitada o bloqueada. Comuníquese con el administrador.");
                        return Page();
                    }
                    return RedirectToPage("./Lockout");
                }
                else
                {
                    if (esPeluquero && usuario != null && auditoria != null)
                    {
                        await auditoria.RegistrarAsync(
                            usuario.Id,
                            "InicioSesion",
                            "Peluquero",
                            ResultadosAuditoria.Error,
                            $"Credenciales inválidas al iniciar sesión (Usuario #{usuario.Id}).");
                    }
                    ModelState.AddModelError(string.Empty, "Correo electrónico o contraseña incorrectos.");
                    return Page();
                }
            }

            // If we got this far, something failed, redisplay form
            return Page();
        }
    }
}

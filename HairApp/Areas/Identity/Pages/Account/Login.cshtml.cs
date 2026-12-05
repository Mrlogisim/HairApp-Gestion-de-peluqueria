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

        public bool CorreoNoConfirmado { get; set; }
        public string EmailPendienteConfirmacion { get; set; }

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

        private string NormalizarReturnUrl(string returnUrl)
        {
            var raiz = Url.Content("~/");
            if (string.IsNullOrWhiteSpace(returnUrl) || !Url.IsLocalUrl(returnUrl))
                return raiz;

            return returnUrl;
        }

        private static bool EsRutaAdministrativaInterna(string returnUrl)
        {
            if (string.IsNullOrWhiteSpace(returnUrl))
                return false;

            string[] prefijosInternos =
            [
                "/Home/Index",
                "/Home/Privacy",
                "/Turnos",
                "/Clientes",
                "/Peluqueros",
                "/Servicios",
                "/Promociones",
                "/Insumos",
                "/Equipamientos",
                "/TiposEquipamiento",
                "/Reportes",
                "/Auditoria"
            ];

            return prefijosInternos.Any(p =>
                returnUrl.StartsWith(p, StringComparison.OrdinalIgnoreCase));
        }

        public async Task OnGetAsync(string returnUrl = null)
        {
            if (!string.IsNullOrEmpty(ErrorMessage))
            {
                ModelState.AddModelError(string.Empty, ErrorMessage);
            }

            returnUrl = NormalizarReturnUrl(returnUrl);

            // Clear the existing external cookie to ensure a clean login process
            await HttpContext.SignOutAsync(IdentityConstants.ExternalScheme);

            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            ReturnUrl = returnUrl;
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl = NormalizarReturnUrl(returnUrl);

            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();

            if (ModelState.IsValid)
            {
                var db = HttpContext?.RequestServices.GetService<ApplicationDbContext>();
                var auditoria = HttpContext?.RequestServices.GetService<AuditoriaService>();
                var emailNorm = Input.Email?.Trim().ToUpperInvariant();

                Usuario usuario = null;
                bool esPeluquero = false;
                bool esCliente = false;
                bool tienePerfilCliente = false;
                bool tieneRolClienteIdentity = false;
                int idClienteVinculado = 0;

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
                        idClienteVinculado = await db.Clientes.AsNoTracking()
                            .Where(c => c.IdUsuario == usuario.Id)
                            .Select(c => c.Id)
                            .FirstOrDefaultAsync();
                        tienePerfilCliente = idClienteVinculado > 0;
                        esCliente = rolEsCliente || tienePerfilCliente;

                        if (esCliente)
                        {
                            tieneRolClienteIdentity = await db.UserRoles
                                .AsNoTracking()
                                .Join(db.Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.Name })
                                .AnyAsync(x => x.UserId == usuario.Id && x.Name != null && x.Name.ToLower() == NombresRol.Cliente.ToLower());
                        }
                    }
                }

                // Bloqueo en Login para cuentas web inactivas de Peluquero o Cliente (con verificación de restablecimiento voluntario para Cliente).
                if ((esPeluquero || esCliente) &&
                    usuario != null &&
                    !string.IsNullOrEmpty(usuario.PasswordHash) &&
                    !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                {
                    if (!esPeluquero && esCliente)
                    {
                        var checkInact = await _signInManager.CheckPasswordSignInAsync(usuario, Input.Password, lockoutOnFailure: true);
                        if (checkInact.IsLockedOut)
                        {
                            return RedirectToPage("./Lockout");
                        }

                        if (!checkInact.Succeeded)
                        {
                            ModelState.AddModelError(string.Empty, "Correo electrónico o contraseña incorrectos.");
                            return Page();
                        }

                        var cuentaAud = HttpContext?.RequestServices.GetService<CuentaClienteAuditoriaService>();
                        var cuentaSvc = HttpContext?.RequestServices.GetService<AutogestionCuentaService>();
                        if (cuentaAud != null && cuentaSvc != null)
                        {
                            var elig = await cuentaAud.EvaluarElegibilidadRestablecimientoAsync(usuario.Id, idClienteVinculado);
                            if (elig.Elegible)
                            {
                                var token = cuentaSvc.GenerarTokenRestablecimiento(usuario.Id, usuario.SecurityStamp ?? string.Empty);
                                return RedirectToPage("./RestablecerCuenta", new { token, returnUrl });
                            }

                            cuentaAud.AgregarEventoSinGuardar(
                                usuario.Id,
                                AccionesAuditoriaCuenta.IntentoRestablecimientoRechazado,
                                new EventoCicloVidaCuentaPayload
                                {
                                    IdUsuarioAfectado = usuario.Id,
                                    IdClienteAfectado = idClienteVinculado,
                                    EstadoAnterior = EstadosRegistro.Inactivo,
                                    EstadoNuevo = EstadosRegistro.Inactivo,
                                    Motivo = elig.MotivoRechazo,
                                    Origen = "Login"
                                },
                                ResultadosAuditoria.Error);
                            await db!.SaveChangesAsync();

                            ModelState.AddModelError(string.Empty, $"Su cuenta se encuentra inactiva. {elig.MotivoRechazo}");
                            return Page();
                        }
                    }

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

                // Cliente activo sin confirmación de correo: validar credenciales primero para no revelar existencia sin contraseña válida
                if (!esPeluquero &&
                    esCliente &&
                    usuario != null &&
                    !string.IsNullOrEmpty(usuario.PasswordHash) &&
                    !usuario.EmailConfirmed)
                {
                    var checkMail = await _signInManager.CheckPasswordSignInAsync(usuario, Input.Password, lockoutOnFailure: true);
                    if (checkMail.IsLockedOut)
                    {
                        return RedirectToPage("./Lockout");
                    }

                    if (checkMail.Succeeded)
                    {
                        CorreoNoConfirmado = true;
                        EmailPendienteConfirmacion = usuario.Email;
                        ModelState.AddModelError(string.Empty, "Debés confirmar tu correo electrónico antes de iniciar sesión en el portal de clientes.");
                        return Page();
                    }

                    ModelState.AddModelError(string.Empty, "Correo electrónico o contraseña incorrectos.");
                    return Page();
                }

                // This doesn't count login failures towards account lockout
                // To enable password failures to trigger account lockout, set lockoutOnFailure: true
                var loginUserName = usuario?.UserName ?? Input.Email.Trim();
                var result = await _signInManager.PasswordSignInAsync(loginUserName, Input.Password, Input.RememberMe, lockoutOnFailure: false);
                if (result.Succeeded)
                {
                    _logger.LogInformation("User logged in.");
                    var esRaiz = string.IsNullOrWhiteSpace(returnUrl) ||
                                 returnUrl == "/" ||
                                 returnUrl == "~/" ||
                                 string.Equals(returnUrl, Url.Content("~/"), StringComparison.OrdinalIgnoreCase);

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

                        if (esRaiz)
                        {
                            return LocalRedirect("/Peluqueros/MiPerfil");
                        }
                    }
                    else if (esCliente && usuario != null)
                    {
                        if (auditoria != null)
                        {
                            await auditoria.RegistrarAsync(
                                usuario.Id,
                                "InicioSesion",
                                "Cliente",
                                ResultadosAuditoria.Exito,
                                $"Inicio de sesión de cliente (Usuario #{usuario.Id}).");
                        }

                        var cuentaConsistente = tienePerfilCliente && tieneRolClienteIdentity;
                        if (cuentaConsistente)
                        {
                            if (esRaiz || EsRutaAdministrativaInterna(returnUrl))
                            {
                                return LocalRedirect("/Autogestion");
                            }
                        }
                        else
                        {
                            TempData["LandingInfo"] = "Tu cuenta de cliente requiere regularización en administración para habilitar el portal de autogestión.";
                            if (esRaiz || EsRutaAdministrativaInterna(returnUrl) || returnUrl.StartsWith("/Autogestion", StringComparison.OrdinalIgnoreCase))
                            {
                                return LocalRedirect(Url.Content("~/"));
                            }
                        }
                    }
                    else if (esRaiz)
                    {
                        return LocalRedirect("/Home/Index");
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

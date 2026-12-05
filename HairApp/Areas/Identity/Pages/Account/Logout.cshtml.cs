// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System;
using System.Security.Claims;
using System.Threading.Tasks;
using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HairApp.Areas.Identity.Pages.Account
{
    public class LogoutModel : PageModel
    {
        private readonly SignInManager<Usuario> _signInManager;
        private readonly ILogger<LogoutModel> _logger;

        public LogoutModel(SignInManager<Usuario> signInManager, ILogger<LogoutModel> logger)
        {
            _signInManager = signInManager;
            _logger = logger;
        }

        public async Task<IActionResult> OnPost(string returnUrl = null)
        {
            if (User?.Identity?.IsAuthenticated == true &&
                int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId) &&
                userId > 0)
            {
                var db = HttpContext?.RequestServices.GetService<ApplicationDbContext>();
                var auditoria = HttpContext?.RequestServices.GetService<AuditoriaService>();
                if (db != null && auditoria != null)
                {
                    var usuario = await db.Usuarios
                        .AsNoTracking()
                        .Include(u => u.Rol)
                        .FirstOrDefaultAsync(u => u.Id == userId);

                    var esPeluquero = usuario != null &&
                        (string.Equals(usuario.Rol?.Name, NombresRol.Peluquero, StringComparison.OrdinalIgnoreCase) ||
                         await db.Peluqueros.AsNoTracking().AnyAsync(p => p.IdUsuario == userId));

                    var esCliente = usuario != null && !esPeluquero &&
                        (string.Equals(usuario.Rol?.Name, NombresRol.Cliente, StringComparison.OrdinalIgnoreCase) ||
                         await db.Clientes.AsNoTracking().AnyAsync(c => c.IdUsuario == userId));

                    if (esPeluquero)
                    {
                        await auditoria.RegistrarAsync(
                            userId,
                            "CierreSesion",
                            "Peluquero",
                            ResultadosAuditoria.Exito,
                            $"Cierre de sesión de peluquero (Usuario #{userId}).");
                    }
                    else if (esCliente)
                    {
                        await auditoria.RegistrarAsync(
                            userId,
                            "CierreSesion",
                            "Cliente",
                            ResultadosAuditoria.Exito,
                            $"Cierre de sesión de cliente (Usuario #{userId}).");
                    }
                }
            }

            await _signInManager.SignOutAsync();
            _logger.LogInformation("User logged out.");
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return LocalRedirect(returnUrl);
            }

            return LocalRedirect(Url.Content("~/"));
        }
    }
}
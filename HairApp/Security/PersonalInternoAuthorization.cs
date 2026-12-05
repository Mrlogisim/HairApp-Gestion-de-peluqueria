using System.Security.Claims;
using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Security
{
    /// <summary>
    /// Restringe el acceso a controladores o acciones administrativas internas exclusivamente
    /// a usuarios activos en base de datos cuyo rol pertenezca al personal interno del salón
    /// (Administrador, Recepcionista o Peluquero). Bloquea cuentas inactivas y el rol Cliente.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class SoloPersonalInternoAttribute : Attribute, IAsyncAuthorizationFilter
    {
        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            if (context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
                return;

            var user = context.HttpContext.User;
            if (user?.Identity?.IsAuthenticated != true)
                return;

            var idClaim = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idClaim, out var userId) || userId <= 0)
            {
                context.Result = new ForbidResult();
                return;
            }

            var db = context.HttpContext.RequestServices.GetService<ApplicationDbContext>();
            if (db == null)
            {
                context.Result = new ForbidResult();
                return;
            }

            var usuario = await db.Usuarios
                .AsNoTracking()
                .Include(u => u.Rol)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (usuario == null || !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
            {
                context.Result = new ForbidResult();
                return;
            }

            var rolNombre = usuario.Rol?.Name;
            var esPersonalInterno =
                string.Equals(rolNombre, NombresRol.Administrador, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rolNombre, NombresRol.Recepcionista, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(rolNombre, NombresRol.Peluquero, StringComparison.OrdinalIgnoreCase);

            if (!esPersonalInterno)
            {
                context.Result = new ForbidResult();
            }
        }
    }
}

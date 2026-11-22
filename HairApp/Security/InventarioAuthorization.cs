using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace HairApp.Security
{
    public static class PermisosSistema
    {
        public const string PolicyGestionInventario = "GestionInventario";
        public const string GestionarInventario = "GestionarInventario";
    }

    public class GestionInventarioRequirement : IAuthorizationRequirement
    {
    }

    /// <summary>
    /// Autoriza el acceso a Gestión de Inventario al rol Administrador o a cualquier usuario activo
    /// cuyo rol tenga asignado el permiso "GestionarInventario" (claim o tabla RolPermisos).
    /// </summary>
    public class GestionInventarioHandler : AuthorizationHandler<GestionInventarioRequirement>
    {
        private readonly ApplicationDbContext _context;

        public GestionInventarioHandler(ApplicationDbContext context)
        {
            _context = context;
        }

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            GestionInventarioRequirement requirement)
        {
            if (context.User.Identity?.IsAuthenticated != true)
                return;

            // Consultar el estado actual del usuario en base de datos para verificar estado activo y rol/permisos
            var idClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (int.TryParse(idClaim, out var userId))
            {
                var usuario = await _context.Usuarios
                    .AsNoTracking()
                    .Include(u => u.Rol)
                    .ThenInclude(r => r!.Rol_permisos!)
                    .ThenInclude(rp => rp.Permiso)
                    .FirstOrDefaultAsync(u => u.Id == userId);

                if (usuario == null || usuario.Estado != EstadosRegistro.Activo)
                    return;

                var esAdmin = string.Equals(usuario.Rol?.Name, NombresRol.Administrador, StringComparison.OrdinalIgnoreCase);
                var tienePermiso = usuario.Rol?.Rol_permisos?.Any(rp =>
                    rp.Permiso != null &&
                    string.Equals(rp.Permiso.nombre, PermisosSistema.GestionarInventario, StringComparison.OrdinalIgnoreCase)) == true;

                if (esAdmin || tienePermiso)
                {
                    context.Succeed(requirement);
                }
                return;
            }

            if (context.User.IsInRole(NombresRol.Administrador) ||
                context.User.HasClaim("Permiso", PermisosSistema.GestionarInventario))
            {
                context.Succeed(requirement);
            }
        }
    }
}

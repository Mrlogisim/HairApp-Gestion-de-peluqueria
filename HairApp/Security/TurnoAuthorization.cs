using System.Security.Claims;
using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Security
{
    public static class PoliticasTurnos
    {
        public const string PolicyGestionTurnos = "GestionTurnos";
        public const string PermisoGestionarTurnos = "GestionarTurnos";
    }

    public class GestionTurnosRequirement : IAuthorizationRequirement
    {
    }

    /// <summary>
    /// Autoriza el acceso al subsistema de Gestión de Turnos exclusivamente a usuarios activos que sean:
    /// - Administrador,
    /// - Peluquero con perfil laboral vinculado, o
    /// - Rol con el permiso "GestionarTurnos" asignado en RolPermisos.
    /// Deniega el acceso al rol Cliente y a cuentas inactivas.
    /// </summary>
    public class GestionTurnosHandler : AuthorizationHandler<GestionTurnosRequirement>
    {
        private readonly ApplicationDbContext _context;

        public GestionTurnosHandler(ApplicationDbContext context)
        {
            _context = context;
        }

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            GestionTurnosRequirement requirement)
        {
            if (context.User.Identity?.IsAuthenticated != true)
                return;

            var idClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idClaim, out var userId) || userId <= 0)
                return;

            var usuario = await _context.Usuarios
                .AsNoTracking()
                .Include(u => u.Rol)
                .ThenInclude(r => r!.Rol_permisos!)
                .ThenInclude(rp => rp.Permiso)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (usuario == null || usuario.Estado != EstadosRegistro.Activo)
                return;

            var rolNombre = usuario.Rol?.Name;
            if (string.Equals(rolNombre, NombresRol.Administrador, StringComparison.OrdinalIgnoreCase))
            {
                context.Succeed(requirement);
                return;
            }

            if (string.Equals(rolNombre, NombresRol.Peluquero, StringComparison.OrdinalIgnoreCase))
            {
                var tienePerfilPeluquero = await _context.Peluqueros
                    .AsNoTracking()
                    .AnyAsync(p => p.IdUsuario == userId);

                if (tienePerfilPeluquero)
                    context.Succeed(requirement);

                return;
            }

            var tienePermiso = usuario.Rol?.Rol_permisos?.Any(rp =>
                rp.Permiso != null &&
                string.Equals(rp.Permiso.nombre, PoliticasTurnos.PermisoGestionarTurnos, StringComparison.OrdinalIgnoreCase)) == true;

            if (tienePermiso)
            {
                context.Succeed(requirement);
            }
        }
    }
}

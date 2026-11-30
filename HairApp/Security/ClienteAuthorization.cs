using System.Security.Claims;
using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Security
{
    public static class PoliticasClientes
    {
        public const string PolicyGestionClientes = "GestionClientes";
    }

    public class GestionClientesRequirement : IAuthorizationRequirement
    {
    }

    /// <summary>
    /// Autoriza las operaciones administrativas de Gestión de Clientes exclusivamente
    /// a usuarios activos en base de datos cuyo rol vigente sea Administrador.
    /// Deniega el acceso a Peluquero, Cliente, otros roles y cuentas inactivas.
    /// </summary>
    public class GestionClientesHandler : AuthorizationHandler<GestionClientesRequirement>
    {
        private readonly ApplicationDbContext _context;

        public GestionClientesHandler(ApplicationDbContext context)
        {
            _context = context;
        }

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            GestionClientesRequirement requirement)
        {
            if (context.User.Identity?.IsAuthenticated != true)
                return;

            var idClaim = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idClaim, out var userId) || userId <= 0)
                return;

            var usuario = await _context.Usuarios
                .AsNoTracking()
                .Include(u => u.Rol)
                .FirstOrDefaultAsync(u => u.Id == userId);

            if (usuario == null || !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                return;

            if (string.Equals(usuario.Rol?.Name, NombresRol.Administrador, StringComparison.OrdinalIgnoreCase))
            {
                context.Succeed(requirement);
            }
        }
    }
}

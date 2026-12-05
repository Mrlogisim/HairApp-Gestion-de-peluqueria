using System.Security.Claims;
using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Security
{
    public static class PoliticasAutogestion
    {
        public const string PolicyAutogestionCliente = "AutogestionCliente";
    }

    public class AutogestionClienteRequirement : IAuthorizationRequirement
    {
    }

    /// <summary>
    /// Autoriza el acceso al Portal de Autogestión exclusivamente a usuarios autenticados en BD
    /// que posean estado Activo, correo electrónico confirmado, rol de dominio Cliente,
    /// asignación vigente del rol Cliente en UsuarioRoles (Identity) y registro Cliente vinculado.
    /// </summary>
    public class AutogestionClienteHandler : AuthorizationHandler<AutogestionClienteRequirement>
    {
        private readonly ApplicationDbContext _context;

        public AutogestionClienteHandler(ApplicationDbContext context)
        {
            _context = context;
        }

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            AutogestionClienteRequirement requirement)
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

            if (usuario == null ||
                !string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase) ||
                !usuario.EmailConfirmed ||
                string.IsNullOrWhiteSpace(usuario.PasswordHash))
            {
                return;
            }

            if (!string.Equals(usuario.Rol?.Name, NombresRol.Cliente, StringComparison.OrdinalIgnoreCase))
                return;

            var tieneRolIdentity = await _context.UserRoles
                .AsNoTracking()
                .Join(
                    _context.Roles.AsNoTracking(),
                    ur => ur.RoleId,
                    r => r.Id,
                    (ur, r) => new { ur.UserId, r.Name })
                .AnyAsync(x => x.UserId == userId && x.Name != null && x.Name.ToLower() == NombresRol.Cliente.ToLower());

            if (!tieneRolIdentity)
                return;

            var tieneCliente = await _context.Clientes
                .AsNoTracking()
                .AnyAsync(c => c.IdUsuario == userId);

            if (tieneCliente)
            {
                context.Succeed(requirement);
            }
        }
    }
}

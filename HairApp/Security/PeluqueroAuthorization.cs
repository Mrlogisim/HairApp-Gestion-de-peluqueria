using HairApp.Data;
using HairApp.Models;
using HairApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace HairApp.Security
{
    public static class PoliticasPeluqueros
    {
        public const string PolicyGestionPeluqueros = "GestionPeluqueros";
        public const string PolicyPerfilPeluquero = "PerfilPeluquero";
    }

    public class GestionPeluquerosRequirement : IAuthorizationRequirement
    {
    }

    public class PerfilPeluqueroRequirement : IAuthorizationRequirement
    {
    }

    /// <summary>
    /// Autoriza operaciones administrativas de Gestión de Peluqueros exclusivamente al rol Administrador activo en BD.
    /// </summary>
    public class GestionPeluquerosHandler : AuthorizationHandler<GestionPeluquerosRequirement>
    {
        private readonly ApplicationDbContext _context;

        public GestionPeluquerosHandler(ApplicationDbContext context)
        {
            _context = context;
        }

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            GestionPeluquerosRequirement requirement)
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

            if (usuario == null || usuario.Estado != EstadosRegistro.Activo)
                return;

            if (string.Equals(usuario.Rol?.Name, NombresRol.Administrador, StringComparison.OrdinalIgnoreCase))
            {
                context.Succeed(requirement);
            }
        }
    }

    /// <summary>
    /// Autoriza acceso al perfil propio exclusivamente a un usuario activo con rol Peluquero y registro Peluquero vinculado.
    /// </summary>
    public class PerfilPeluqueroHandler : AuthorizationHandler<PerfilPeluqueroRequirement>
    {
        private readonly ApplicationDbContext _context;

        public PerfilPeluqueroHandler(ApplicationDbContext context)
        {
            _context = context;
        }

        protected override async Task HandleRequirementAsync(
            AuthorizationHandlerContext context,
            PerfilPeluqueroRequirement requirement)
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

            if (usuario == null || usuario.Estado != EstadosRegistro.Activo)
                return;

            if (!string.Equals(usuario.Rol?.Name, NombresRol.Peluquero, StringComparison.OrdinalIgnoreCase))
                return;

            var tienePerfil = await _context.Peluqueros
                .AsNoTracking()
                .AnyAsync(p => p.IdUsuario == userId);

            if (tienePerfil)
            {
                context.Succeed(requirement);
            }
        }
    }
}

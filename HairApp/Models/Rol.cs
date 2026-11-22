using Microsoft.AspNetCore.Identity;

namespace HairApp.Models
{
    /// <summary>Entidad "Rol" del modelo oficial 2026, unificada con Identity (IdentityRole&lt;int&gt;).</summary>
    public class Rol : IdentityRole<int>
    {
        public string? Descripcion { get; set; }

        // Rol (1) ─── (N) Usuario
        public ICollection<Usuario>? Usuarios { get; set; }

        // Relación con permisos (N:M mediante Rol_Permisos)
        public ICollection<Rol_Permiso>? Rol_permisos { get; set; }
    }
}

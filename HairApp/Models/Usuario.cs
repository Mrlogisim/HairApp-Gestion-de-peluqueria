using Microsoft.AspNetCore.Identity;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>
    /// Entidad "Usuario" del modelo oficial 2026, unificada con ASP.NET Core Identity (IdentityUser&lt;int&gt;).
    /// - contraseña  -> PasswordHash (Identity); no existe columna de contraseña en claro.
    /// - email       -> Email (Identity).
    /// - Clientes presenciales: Usuario mínimo con PasswordHash nulo (no puede iniciar sesión).
    /// </summary>
    [Table("Usuarios")]
    public class Usuario : IdentityUser<int>
    {
        [Required]
        [MaxLength(100)]
        public string Nombre { get; set; } = string.Empty;

        [Required]
        [MaxLength(100)]
        public string Apellido { get; set; } = string.Empty;

        [MaxLength(30)]
        public string? Telefono { get; set; }

        [Column("dni")]
        [MaxLength(20)]
        public string? Dni { get; set; }

        [Column("fotoPerfil")]
        [MaxLength(512)]
        public string? FotoPerfil { get; set; }

        [Required]
        [MaxLength(30)]
        public string Estado { get; set; } = EstadosRegistro.Activo;

        // FK a Rol (Rol 1 ─── N Usuario)
        public int IdRol { get; set; }
        public Rol? Rol { get; set; }

        // Perfiles y trazabilidad
        public ICollection<Cliente>? Clientes { get; set; }
        public ICollection<Peluquero>? Peluqueros { get; set; }
        public ICollection<Auditoria>? Auditorias { get; set; }
        public ICollection<MovimientoInventario>? MovimientosInventario { get; set; }
    }
}

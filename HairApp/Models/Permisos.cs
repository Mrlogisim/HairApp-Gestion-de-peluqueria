using System.ComponentModel.DataAnnotations;

namespace HairApp.Models
{
    public class Permisos
    {
        [Key]
        public int Id_permiso { get; set; }

        [Required]
        [MaxLength(100)]
        public string nombre { get; set; } = string.Empty;

        public string? Descripcion { get; set; }

        // Relación con rol (N:M mediante Rol_Permisos)
        public ICollection<Rol_Permiso>? Rol_permisos { get; set; }
    }
}

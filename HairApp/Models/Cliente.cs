using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>
    /// Entidad "Cliente" del modelo oficial 2026: id_cliente, id_usuario, fecha_nacimiento.
    /// Los datos personales viven en <see cref="Usuario"/>; las propiedades [NotMapped] son accesos de
    /// conveniencia (decisión D-04) para que servicios y vistas existentes sigan compilando.
    /// </summary>
    public class Cliente
    {
        [Key]
        [Column("Id_cliente")] // nombre físico existente (se conserva)
        public int Id { get; set; }

        // FK a Usuario (nombre físico existente "UsuarioId"); el cliente presencial también tiene un Usuario mínimo.
        [Column("UsuarioId")]
        public int IdUsuario { get; set; }

        [ForeignKey(nameof(IdUsuario))]
        [ValidateNever]
        public Usuario? Usuario { get; set; }

        [Column("fecha_nacimiento")]
        public DateOnly? FechaNacimiento { get; set; }

        // ---- Accesos de conveniencia hacia Usuario (no se persisten en Clientes) ----
        [NotMapped]
        [Required]
        [MaxLength(50)]
        public string Nombre
        {
            get => Usuario?.Nombre ?? string.Empty;
            set => (Usuario ??= new Usuario()).Nombre = value;
        }

        [NotMapped]
        [Required]
        [MaxLength(50)]
        public string Apellido
        {
            get => Usuario?.Apellido ?? string.Empty;
            set => (Usuario ??= new Usuario()).Apellido = value;
        }

        [NotMapped]
        public string? DNI
        {
            get => Usuario?.Dni;
            set => (Usuario ??= new Usuario()).Dni = value;
        }

        [NotMapped]
        [Phone]
        public string? Telefono
        {
            get => Usuario?.Telefono;
            set => (Usuario ??= new Usuario()).Telefono = value;
        }

        [NotMapped]
        public string? Email
        {
            get => Usuario?.Email;
            set => (Usuario ??= new Usuario()).Email = value;
        }

        // Cliente 1 ─── N Turno / ClientePromocion
        public ICollection<Turno>? Turnos { get; set; }
        public ICollection<ClientePromocion>? ClientePromociones { get; set; }
    }
}

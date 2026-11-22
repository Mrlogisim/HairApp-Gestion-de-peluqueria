using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>
    /// Entidad "Peluquero" del modelo oficial 2026: id_peluquero, id_usuario, fecha_contratacion,
    /// descripcion, comision, especialidad. Nombre/apellido/teléfono/email/estado viven en <see cref="Usuario"/>
    /// (propiedades [NotMapped] de conveniencia, decisión D-04).
    /// </summary>
    public class Peluquero
    {
        [Key]
        public int Id { get; set; }

        // FK a Usuario (nombre físico existente "UsuarioId")
        [Column("UsuarioId")]
        public int IdUsuario { get; set; }

        [ForeignKey(nameof(IdUsuario))]
        [ValidateNever]
        public Usuario? Usuario { get; set; }

        [Column("fecha_contratacion")]
        public DateOnly? FechaContratacion { get; set; }

        [Column("descripcion")]
        public string? Descripcion { get; set; }

        // Porcentaje 0-100 (tipos_datos: numeric(5,2))
        [Column("comision")]
        [Precision(5, 2)]
        public decimal Comision { get; set; }

        [Display(Name = "Especialidad")]
        [StringLength(100)]
        public string? Especialidad { get; set; }

        // ---- Accesos de conveniencia hacia Usuario (no se persisten en Peluqueros) ----
        [NotMapped]
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(50)]
        public string Nombre
        {
            get => Usuario?.Nombre ?? string.Empty;
            set => (Usuario ??= new Usuario()).Nombre = value;
        }

        [NotMapped]
        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(50)]
        public string Apellido
        {
            get => Usuario?.Apellido ?? string.Empty;
            set => (Usuario ??= new Usuario()).Apellido = value;
        }

        [NotMapped]
        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [Phone]
        [Display(Name = "Teléfono")]
        public string Telefono
        {
            get => Usuario?.Telefono ?? string.Empty;
            set => (Usuario ??= new Usuario()).Telefono = value;
        }

        [NotMapped]
        [EmailAddress]
        [Display(Name = "Correo electrónico")]
        public string? Email
        {
            get => Usuario?.Email;
            set => (Usuario ??= new Usuario()).Email = value;
        }

        [NotMapped]
        [Display(Name = "Activo")]
        public bool Activo
        {
            get => Usuario == null || Usuario.Estado == EstadosRegistro.Activo;
            set => (Usuario ??= new Usuario()).Estado = value ? EstadosRegistro.Activo : EstadosRegistro.Inactivo;
        }

        // Peluquero 1 ─── N AgendaPeluquero / TurnoDetalles / PeluqueroServicio
        public ICollection<AgendaPeluquero>? Agendas { get; set; }
        public ICollection<PeluqueroServicio>? PeluqueroServicios { get; set; }
        public ICollection<TurnoDetalles>? TurnoDetalles { get; set; }
    }
}

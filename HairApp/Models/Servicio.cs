using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    public class Servicio
    {
        // PK confirmada: id_servicio (V-01 cerrada)
        [Key]
        public int Id_servicio { get; set; }

        [Required(ErrorMessage = "El nombre del servicio es obligatorio.")]
        [StringLength(100)]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El precio es obligatorio.")]
        [Range(0, double.MaxValue, ErrorMessage = "El precio debe ser un valor positivo.")]
        [Precision(14, 2)]
        public decimal Precio { get; set; }

        [Required(ErrorMessage = "La descripción es obligatoria.")]
        [StringLength(500)]
        public string Descripcion { get; set; } = string.Empty;

        // Duración en minutos
        [Required(ErrorMessage = "La duración es obligatoria.")]
        [Range(1, int.MaxValue, ErrorMessage = "La duración debe ser al menos 1 minuto.")]
        public int Duracion { get; set; }

        // Baja lógica (activo / inactivo)
        [Column("estado")]
        [StringLength(30)]
        public string Estado { get; set; } = EstadosRegistro.Activo;

        // Relaciones (N:M mediante tablas asociativas; todas anulables para no afectar el binding MVC)
        public ICollection<PeluqueroServicio>? PeluqueroServicios { get; set; }
        public ICollection<ServicioInsumo>? ServicioInsumo { get; set; }
        public ICollection<ServicioTipoEquipamiento>? ServicioTipoEquipamientos { get; set; }
        public ICollection<PromoServicio>? PromoServicios { get; set; }
        public ICollection<TurnoDetalles>? TurnoDetalles { get; set; }
        public ICollection<VentaDetalle>? VentaDetalles { get; set; }
    }
}

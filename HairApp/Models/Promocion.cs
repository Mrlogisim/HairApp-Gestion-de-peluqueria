using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    [Table("Promocion")]
    public class Promocion
    {
        [Key]
        [Column("id_promocion")]
        public int Id_Promocion { get; set; }

        [Column("nombre")]
        [MaxLength(150)]
        public string Nombre { get; set; } = string.Empty;

        [Column("descripcion")]
        public string? Descripcion { get; set; }

        [Column("tipo_descuento")]
        [MaxLength(30)]
        public string TipoDescuento { get; set; } = string.Empty;

        // Porcentual o monetario según tipo_descuento
        [Column("valor")]
        [Precision(14, 2)]
        public decimal Valor { get; set; }

        [Column("fecha_inicio")]
        public DateOnly FechaInicio { get; set; }

        [Column("fecha_fin")]
        public DateOnly FechaFin { get; set; }

        [Column("estado")]
        [MaxLength(30)]
        public string Estado { get; set; } = string.Empty;

        public ICollection<PromoServicio>? PromoServicios { get; set; }
        public ICollection<ClientePromocion>? ClientePromociones { get; set; }
    }
}

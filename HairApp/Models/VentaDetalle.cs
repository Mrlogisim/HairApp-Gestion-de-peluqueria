using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    [Table("VentaDetalle")]
    public class VentaDetalle
    {
        [Key]
        [Column("id_venta_detalle")]
        public int IdVentaDetalle { get; set; }

        [Column("id_servicio")]
        public int IdServicio { get; set; }

        [ForeignKey(nameof(IdServicio))]
        public Servicio? Servicio { get; set; }

        [Column("id_venta_turno")]
        public int IdVentaTurno { get; set; }

        [ForeignKey(nameof(IdVentaTurno))]
        public VentaTurno? VentaTurno { get; set; }

        // Precio histórico del servicio al momento de facturarlo, antes de aplicar descuentos.
        [Column("precio_servicio")]
        [Precision(14, 2)]
        public decimal PrecioServicio { get; set; }
    }
}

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

        [Column("cantidad")]
        public int Cantidad { get; set; }

        // Precio histórico unitario
        [Column("precio_unitario")]
        [Precision(14, 2)]
        public decimal PrecioUnitario { get; set; }

        [Column("subtotal")]
        [Precision(14, 2)]
        public decimal Subtotal { get; set; }
    }
}

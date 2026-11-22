using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    [Table("VentaTurno")]
    public class VentaTurno
    {
        [Key]
        [Column("id_venta_turno")]
        public int IdVentaTurno { get; set; }

        [Column("id_turno")]
        public int IdTurno { get; set; }

        [ForeignKey(nameof(IdTurno))]
        public Turno? Turno { get; set; }

        [Column("comprobante")]
        [MaxLength(120)]
        public string? Comprobante { get; set; }

        [Column("seña")]
        [Precision(14, 2)]
        public decimal Seña { get; set; }

        // Instante en UTC
        [Column("fecha_hora")]
        public DateTime FechaHora { get; set; }

        [Column("subtotal")]
        [Precision(14, 2)]
        public decimal Subtotal { get; set; }

        // Importe aplicado (histórico, no se recalcula)
        [Column("descuento")]
        [Precision(14, 2)]
        public decimal Descuento { get; set; }

        [Column("total")]
        [Precision(14, 2)]
        public decimal Total { get; set; }

        [Column("estado")]
        [MaxLength(30)]
        public string Estado { get; set; } = string.Empty;

        public ICollection<VentaDetalle>? Detalles { get; set; }
    }
}

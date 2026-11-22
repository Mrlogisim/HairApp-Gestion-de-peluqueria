using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Trazabilidad de consumos, ajustes y bajas sobre un envase físico (id_insumo obligatorio).</summary>
    [Table("MovimientoInventario")]
    public class MovimientoInventario
    {
        [Key]
        [Column("id_movimiento")]
        public int IdMovimiento { get; set; }

        [Column("id_insumo")]
        public int IdInsumo { get; set; }

        [ForeignKey(nameof(IdInsumo))]
        public Insumo? Insumo { get; set; }

        [Column("id_usuario")]
        public int IdUsuario { get; set; }

        [ForeignKey(nameof(IdUsuario))]
        public Usuario? Usuario { get; set; }

        // Fecha y hora exactas del evento (UTC)
        [Column("fecha")]
        public DateTime Fecha { get; set; }

        [Column("tipo_movimiento")]
        [MaxLength(40)]
        public string TipoMovimiento { get; set; } = string.Empty;

        [Column("cantidad")]
        [Precision(12, 3)]
        public decimal Cantidad { get; set; }

        [Column("motivo")]
        public string? Motivo { get; set; }
    }
}

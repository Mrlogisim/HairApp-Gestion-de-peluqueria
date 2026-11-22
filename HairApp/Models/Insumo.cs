using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>
    /// Nivel 3 del inventario: envase / unidad física individual de un lote (5 columnas oficiales, decisión D-02:
    /// id_insumo, id_lote, fecha_apertura, cantidad_restante, estado). El tipo se obtiene a través del lote.
    /// El esquema plano anterior (2025) se conserva sin pérdida en la tabla "Insumo_legacy_2025".
    /// </summary>
    [Table("Insumo")]
    public class Insumo
    {
        [Key]
        [Column("id_insumo")]
        public int IdInsumo { get; set; }

        // FK obligatoria al lote (incluso una unidad individual pertenece a un lote de cantidad 1)
        [Column("id_lote")]
        public int IdLote { get; set; }

        [ForeignKey(nameof(IdLote))]
        public LoteInsumo? Lote { get; set; }

        [Column("fecha_apertura")]
        public DateOnly? FechaApertura { get; set; }

        [Column("cantidad_restante")]
        [Precision(12, 3)]
        public decimal CantidadRestante { get; set; }

        [Column("estado")]
        [MaxLength(30)]
        public string Estado { get; set; } = string.Empty;

        public ICollection<MovimientoInventario>? Movimientos { get; set; }
    }
}

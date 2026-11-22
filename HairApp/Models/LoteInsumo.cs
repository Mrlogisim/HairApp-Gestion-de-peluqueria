using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Nivel 2 del inventario: lote de ingreso. Un ingreso de una sola unidad es un lote con cantidad_envases = 1.</summary>
    [Table("LoteInsumo")]
    public class LoteInsumo
    {
        [Key]
        [Column("id_lote")]
        public int IdLote { get; set; }

        [Column("id_tipoInsumo")]
        public int IdTipoInsumo { get; set; }

        [ForeignKey(nameof(IdTipoInsumo))]
        public TipoInsumo? TipoInsumo { get; set; }

        // Decisión funcional vigente: todo LoteInsumo debe estar asociado obligatoriamente a una Compra
        [Column("id_compra")]
        public int IdCompra { get; set; }

        [ForeignKey(nameof(IdCompra))]
        public Compra? Compra { get; set; }

        [Column("nro_lote")]
        [MaxLength(80)]
        public string? NroLote { get; set; }

        [Column("fecha_ingreso")]
        public DateOnly FechaIngreso { get; set; }

        [Column("fecha_vencimiento")]
        public DateOnly? FechaVencimiento { get; set; }

        [Column("cantidad_envases")]
        public int CantidadEnvases { get; set; }

        [Column("costo_unitario")]
        [Precision(14, 2)]
        public decimal CostoUnitario { get; set; }

        public ICollection<Insumo>? Insumos { get; set; }
    }
}

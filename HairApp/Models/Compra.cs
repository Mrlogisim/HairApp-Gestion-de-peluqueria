using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Cabecera de adquisición. "proveedor" es atributo (no existe entidad Proveedor).</summary>
    [Table("Compra")]
    public class Compra
    {
        [Key]
        [Column("id_compra")]
        public int IdCompra { get; set; }

        [Column("fecha_compra")]
        public DateOnly FechaCompra { get; set; }

        [Column("comprobante")]
        [MaxLength(120)]
        public string? Comprobante { get; set; }

        [Column("proveedor")]
        [MaxLength(150)]
        public string? Proveedor { get; set; }

        [Column("total")]
        [Precision(14, 2)]
        public decimal Total { get; set; }

        public ICollection<LoteInsumo>? Lotes { get; set; }
    }
}

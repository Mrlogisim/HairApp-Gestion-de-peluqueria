using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Nivel 1 del inventario: producto de catálogo (no es un envase físico). "marca" es atributo, no entidad.</summary>
    [Table("TipoInsumo")]
    public class TipoInsumo
    {
        [Key]
        [Column("id_tipoInsumo")]
        public int IdTipoInsumo { get; set; }

        [Required(ErrorMessage = "El nombre es obligatorio")]
        [Column("nombre")]
        [StringLength(150)]
        public string Nombre { get; set; } = string.Empty;

        [Column("marca")]
        [StringLength(100)]
        public string? Marca { get; set; }

        [Required(ErrorMessage = "La unidad de medida es obligatoria")]
        [Column("unidad_medida")]
        [StringLength(20)]
        [Display(Name = "Unidad de medida")]
        public string UnidadMedida { get; set; } = string.Empty;

        // Cantidad nominal por envase, expresada en unidad_medida
        [Range(typeof(decimal), "0.001", "999999999", ErrorMessage = "El contenido neto debe ser mayor a 0")]
        [Column("contenido_neto")]
        [Precision(12, 3)]
        [Display(Name = "Contenido neto")]
        public decimal ContenidoNeto { get; set; }

        // Interpretado como cantidad de envases (T-08 pendiente de confirmar)
        [Range(0, int.MaxValue, ErrorMessage = "El stock mínimo debe ser mayor o igual a 0")]
        [Column("stock_minimo")]
        [Display(Name = "Stock mínimo")]
        public int StockMinimo { get; set; }

        [Column("estado_tipoInsumo")]
        [StringLength(30)]
        [Display(Name = "Estado")]
        public string EstadoTipoInsumo { get; set; } = EstadosRegistro.Activo;

        public ICollection<LoteInsumo>? Lotes { get; set; }
        public ICollection<ServicioInsumo>? ServicioInsumo { get; set; }
    }
}

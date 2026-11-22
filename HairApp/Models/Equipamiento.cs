using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Equipamiento existente. "marca" es atributo de texto; sin fecha_adquisicion ni UnidadEquipamiento (D-05).</summary>
    [Table("Equipamiento")]
    public class Equipamiento
    {
        [Key]
        [Column("id_equipamiento")]
        public int IdEquipamiento { get; set; }

        [Column("id_tipoEquipamiento")]
        public int IdTipoEquipamiento { get; set; }

        [ForeignKey(nameof(IdTipoEquipamiento))]
        public TipoEquipamiento? TipoEquipamiento { get; set; }

        [Column("nombre")]
        [MaxLength(150)]
        public string Nombre { get; set; } = string.Empty;

        [Column("marca")]
        [MaxLength(100)]
        public string? Marca { get; set; }

        [Column("nro_serie")]
        [MaxLength(100)]
        public string? NroSerie { get; set; }

        [Column("cantidad")]
        public int Cantidad { get; set; }

        [Column("estado")]
        [MaxLength(30)]
        public string Estado { get; set; } = string.Empty;
    }
}

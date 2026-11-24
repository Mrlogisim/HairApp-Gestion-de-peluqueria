using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Relación N:M entre TipoEquipamiento y Equipamiento. PK compuesta (id_tipoEquipamiento, id_equipamiento).</summary>
    [Table("DetalleEquipamiento")]
    public class DetalleEquipamiento
    {
        [Column("id_tipoEquipamiento")]
        public int IdTipoEquipamiento { get; set; }
        public TipoEquipamiento? TipoEquipamiento { get; set; }

        [Column("id_equipamiento")]
        public int IdEquipamiento { get; set; }
        public Equipamiento? Equipamiento { get; set; }
    }
}

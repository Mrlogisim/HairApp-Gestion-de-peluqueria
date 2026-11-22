using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>PK compuesta (id_servicio, id_tipoEquipamiento).</summary>
    [Table("ServicioTipoEquipamiento")]
    public class ServicioTipoEquipamiento
    {
        [Column("id_servicio")]
        public int IdServicio { get; set; }
        public Servicio? Servicio { get; set; }

        [Column("id_tipoEquipamiento")]
        public int IdTipoEquipamiento { get; set; }
        public TipoEquipamiento? TipoEquipamiento { get; set; }

        [Column("cantidad_requerida")]
        public int CantidadRequerida { get; set; }
    }
}

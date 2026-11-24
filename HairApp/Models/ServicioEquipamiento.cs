using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Relación N:M entre Servicio y Equipamiento concreto. PK compuesta (id_servicio, id_equipamiento).</summary>
    [Table("ServicioEquipamiento")]
    public class ServicioEquipamiento
    {
        [Column("id_servicio")]
        public int IdServicio { get; set; }
        public Servicio? Servicio { get; set; }

        [Column("id_equipamiento")]
        public int IdEquipamiento { get; set; }
        public Equipamiento? Equipamiento { get; set; }

        [Column("cantidad_requerida")]
        public int CantidadRequerida { get; set; }
    }
}

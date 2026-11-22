using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>PK compuesta (id_servicio, id_promocion).</summary>
    [Table("PromoServicio")]
    public class PromoServicio
    {
        [Column("id_servicio")]
        public int IdServicio { get; set; }
        public Servicio? Servicio { get; set; }

        [Column("id_promocion")]
        public int IdPromocion { get; set; }
        public Promocion? Promocion { get; set; }
    }
}

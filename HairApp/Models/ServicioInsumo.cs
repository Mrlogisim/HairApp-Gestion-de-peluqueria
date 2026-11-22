using Microsoft.EntityFrameworkCore;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>
    /// "ServicioInsumo": receta de un servicio. Vincula Servicio con <see cref="TipoInsumo"/> (no con un envase físico).
    /// PK compuesta (id_tipoInsumo, id_servicio).
    /// </summary>
    [Table("ServicioInsumo")]
    public class ServicioInsumo
    {
        [Column("id_tipoInsumo")]
        public int Id_TipoInsumo { get; set; }
        public TipoInsumo? TipoInsumo { get; set; }

        [Column("id_servicio")]
        public int Id_Servicio { get; set; }
        public Servicio? Servicio { get; set; }

        [Column("cantidad_estimada")]
        [Precision(12, 3)]
        public decimal Cantidad_Estimada { get; set; }
    }
}

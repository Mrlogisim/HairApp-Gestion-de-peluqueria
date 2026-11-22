using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    [Table("TipoEquipamiento")]
    public class TipoEquipamiento
    {
        [Key]
        [Column("id_tipoEquipamiento")]
        public int IdTipoEquipamiento { get; set; }

        [Column("nombre")]
        [MaxLength(120)]
        public string Nombre { get; set; } = string.Empty;

        [Column("descripcion")]
        public string? Descripcion { get; set; }

        [Column("estado_tipoEquipo")]
        [MaxLength(30)]
        public string EstadoTipoEquipo { get; set; } = string.Empty;

        public ICollection<Equipamiento>? Equipamientos { get; set; }
        public ICollection<ServicioTipoEquipamiento>? ServicioTipoEquipamientos { get; set; }
    }
}

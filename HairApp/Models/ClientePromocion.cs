using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    [Table("ClientePromocion")]
    public class ClientePromocion
    {
        [Key]
        [Column("id_cliente_promocion")]
        public int IdClientePromocion { get; set; }

        [Column("id_promocion")]
        public int IdPromocion { get; set; }

        [ForeignKey(nameof(IdPromocion))]
        public Promocion? Promocion { get; set; }

        [Column("id_cliente")]
        public int IdCliente { get; set; }

        [ForeignKey(nameof(IdCliente))]
        public Cliente? Cliente { get; set; }

        // Opcional hasta que la promoción se vincule a un turno (V-05)
        [Column("id_turno")]
        public int? IdTurno { get; set; }

        [ForeignKey(nameof(IdTurno))]
        public Turno? Turno { get; set; }

        [Column("estado")]
        [MaxLength(30)]
        public string Estado { get; set; } = string.Empty;

        // Sin UNIQUE(id_cliente, anio_beneficio) global: la regla depende del tipo de promoción
        [Column("anio_beneficio")]
        public int AnioBeneficio { get; set; }

        [Column("fecha_asignacion")]
        public DateOnly FechaAsignacion { get; set; }
    }
}

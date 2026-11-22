using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    [Table("Reseña")]
    public class Reseña
    {
        [Key]
        [Column("id_reseña")]
        public int IdReseña { get; set; }

        [Column("id_turno")]
        public int IdTurno { get; set; }

        [ForeignKey(nameof(IdTurno))]
        public Turno? Turno { get; set; }

        [Column("calificacion")]
        public short Calificacion { get; set; }

        [Column("comentario")]
        public string? Comentario { get; set; }
    }
}

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Ausencia, vacaciones o bloqueo puntual de una agenda (instantes en UTC).</summary>
    [Table("ExcepcionHorario")]
    public class ExcepcionHorario
    {
        [Key]
        [Column("id_excepcion")]
        public int IdExcepcion { get; set; }

        [Column("id_agenda")]
        public int IdAgenda { get; set; }

        [ForeignKey(nameof(IdAgenda))]
        public AgendaPeluquero? Agenda { get; set; }

        [Column("fecha_desde")]
        public DateTime FechaDesde { get; set; }

        [Column("fecha_hasta")]
        public DateTime FechaHasta { get; set; }

        [Column("motivo")]
        [MaxLength(150)]
        public string Motivo { get; set; } = string.Empty;
    }
}

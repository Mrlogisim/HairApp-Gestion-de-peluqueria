using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Franja de atención semanal recurrente de una agenda.</summary>
    [Table("HorarioSemanalDetalle")]
    public class HorarioSemanalDetalle
    {
        [Key]
        [Column("id_horario_detalle")]
        public int IdHorarioDetalle { get; set; }

        [Column("id_agenda")]
        public int IdAgenda { get; set; }

        [ForeignKey(nameof(IdAgenda))]
        public AgendaPeluquero? Agenda { get; set; }

        [Column("tipo_turno")]
        [MaxLength(30)]
        public string TipoTurno { get; set; } = string.Empty;

        // Convención propuesta ISO: 1 = lunes ... 7 = domingo
        [Column("dia_semana")]
        public short DiaSemana { get; set; }

        [Column("hora_inicio")]
        public TimeOnly HoraInicio { get; set; }

        [Column("hora_fin")]
        public TimeOnly HoraFin { get; set; }
    }
}

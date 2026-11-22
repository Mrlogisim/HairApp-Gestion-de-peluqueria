using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Vigencia general de la agenda de un peluquero (reemplaza a la clase plana "Agenda").</summary>
    [Table("AgendaPeluquero")]
    public class AgendaPeluquero
    {
        [Key]
        [Column("id_agenda")]
        public int IdAgenda { get; set; }

        [Column("id_peluquero")]
        public int IdPeluquero { get; set; }

        [ForeignKey(nameof(IdPeluquero))]
        public Peluquero? Peluquero { get; set; }

        [Column("fecha_desde")]
        public DateOnly FechaDesde { get; set; }

        [Column("fecha_hasta")]
        public DateOnly? FechaHasta { get; set; }

        [Column("estado")]
        [MaxLength(30)]
        public string Estado { get; set; } = string.Empty;

        public ICollection<HorarioSemanalDetalle>? HorariosSemanales { get; set; }
        public ICollection<ExcepcionHorario>? Excepciones { get; set; }
    }
}

using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class CrearResenaDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Turno inválido.")]
        public int IdTurno { get; set; }

        [Range(1, 5, ErrorMessage = "La calificación debe estar entre 1 y 5 estrellas.")]
        public short Calificacion { get; set; }

        [StringLength(500, ErrorMessage = "El comentario no puede superar los 500 caracteres.")]
        public string? Comentario { get; set; }
    }

    public class ResenaItemVm
    {
        public int IdResena { get; set; }
        public int IdTurno { get; set; }
        public DateOnly FechaTurno { get; set; }
        public TimeOnly HoraInicio { get; set; }
        public short Calificacion { get; set; }
        public string? Comentario { get; set; }
        public List<string> Servicios { get; set; } = new();
        public List<string> Profesionales { get; set; } = new();
        public DateTime? FechaFinalizacionLocal { get; set; }
    }

    public class TurnoPendienteResenaVm
    {
        public int IdTurno { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public string Estado { get; set; } = string.Empty;
        public List<string> Servicios { get; set; } = new();
        public List<string> Profesionales { get; set; } = new();
        public DateTime? FechaFinalizacionLocal { get; set; }
        public DateOnly? FechaLimiteResenaLocal { get; set; }
        public string? MotivoNoHabilitado { get; set; }
    }

    public class MisResenasPaginaVm
    {
        public List<ResenaItemVm> Realizadas { get; set; } = new();
        public List<TurnoPendienteResenaVm> PendientesResena { get; set; } = new();
        public List<TurnoPendienteResenaVm> ConcluidosNoElegibles { get; set; } = new();
        public int DiasParaResenar { get; set; } = 30;
        public int LongitudMaximaComentario { get; set; } = 500;
        public CrearResenaDto Input { get; set; } = new();
    }
}

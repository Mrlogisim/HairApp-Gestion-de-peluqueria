namespace HairApp.Models
{
    /// <summary>
    /// Entidad asociativa "TurnoDetalles": PK compuesta (id_peluquero, id_turno, id_servicio).
    /// Se corrigió la FK de Id_Servicio, que apuntaba por error a Cliente: ahora apunta a Servicio.
    /// </summary>
    public class TurnoDetalles
    {
        public int Id_Turno { get; set; }
        public int Id_Servicio { get; set; }
        public int Id_Peluquero { get; set; }

        public Turno? Turno { get; set; }
        public Servicio? Servicio { get; set; }
        public Peluquero? Peluquero { get; set; }
    }
}

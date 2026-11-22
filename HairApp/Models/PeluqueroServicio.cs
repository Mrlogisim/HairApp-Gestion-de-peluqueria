namespace HairApp.Models
{
    /// <summary>Entidad asociativa "PeluqueroServicio" (PK compuesta id_peluquero + id_servicio).</summary>
    public class PeluqueroServicio
    {
        // Clave foránea a Peluquero
        public int PeluqueroId { get; set; }
        public Peluquero? Peluquero { get; set; }

        // Clave foránea a Servicio
        public int ServicioId { get; set; }
        public Servicio? Servicio { get; set; }
    }
}

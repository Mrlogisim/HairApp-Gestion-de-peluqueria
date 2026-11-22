using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    /// <summary>Entidad "Turno": un cliente por turno (no existe reserva grupal; ver TurnoClientes retirada).</summary>
    public class Turno
    {
        [Key]
        public int Id_Turno { get; set; }

        [Column("id_cliente")]
        public int IdCliente { get; set; }

        [ForeignKey(nameof(IdCliente))]
        [ValidateNever]
        public Cliente? Cliente { get; set; }

        public DateOnly Fecha { get; set; }
        public TimeOnly Hora_Inicio { get; set; }
        public TimeOnly Hora_Fin { get; set; }

        [MaxLength(30)]
        public string Estado { get; set; } = string.Empty;

        [Column("observacion")]
        public string? Observacion { get; set; }

        // Turno 1 ─── N TurnoDetalles (Peluquero + Servicio por turno)
        public ICollection<TurnoDetalles>? Detalles { get; set; }

        // Sin UNIQUE físico (V-04 pendiente): se modelan como colecciones.
        public ICollection<Reseña>? Reseñas { get; set; }
        public ICollection<VentaTurno>? Ventas { get; set; }
        public ICollection<ClientePromocion>? ClientePromociones { get; set; }
    }
}

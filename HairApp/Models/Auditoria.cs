using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HairApp.Models
{
    [Table("Auditoria")]
    public class Auditoria
    {
        [Key]
        [Column("id_auditoria")]
        public int IdAuditoria { get; set; }

        // Nulable: política pendiente para eventos de seguridad sin sesión autenticada (tipos_datos T: "NO*").
        [Column("id_usuario")]
        public int? IdUsuario { get; set; }

        [ForeignKey(nameof(IdUsuario))]
        public Usuario? Usuario { get; set; }

        // Instante del evento en UTC
        [Column("fechaHora")]
        public DateTime FechaHora { get; set; }

        [Column("tipoAccion")]
        [MaxLength(50)]
        public string TipoAccion { get; set; } = string.Empty;

        [Column("entidadAfectada")]
        [MaxLength(100)]
        public string EntidadAfectada { get; set; } = string.Empty;

        [Column("resultado")]
        [MaxLength(40)]
        public string Resultado { get; set; } = string.Empty;

        [Column("descripcion")]
        public string? Descripcion { get; set; }
    }
}

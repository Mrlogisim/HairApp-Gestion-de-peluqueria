using HairApp.Data;
using HairApp.Models;

namespace HairApp.Services
{
    public class AuditoriaService
    {
        private readonly ApplicationDbContext _context;

        public AuditoriaService(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <summary>
        /// Agrega un registro de auditoría al DbContext actual sin invocar SaveChangesAsync,
        /// permitiendo que participe en una transacción abierta y se revierta ante fallo.
        /// </summary>
        public void AgregarSinGuardar(
            int? idUsuario,
            string tipoAccion,
            string entidadAfectada,
            string resultado,
            string? descripcion = null)
        {
            _context.Auditorias.Add(new Auditoria
            {
                IdUsuario = idUsuario,
                FechaHora = DateTime.UtcNow,
                TipoAccion = tipoAccion,
                EntidadAfectada = entidadAfectada,
                Resultado = resultado,
                Descripcion = descripcion
            });
        }

        public async Task RegistrarAsync(
            int? idUsuario,
            string tipoAccion,
            string entidadAfectada,
            string resultado,
            string? descripcion = null)
        {
            AgregarSinGuardar(idUsuario, tipoAccion, entidadAfectada, resultado, descripcion);
            await _context.SaveChangesAsync();
        }
    }
}

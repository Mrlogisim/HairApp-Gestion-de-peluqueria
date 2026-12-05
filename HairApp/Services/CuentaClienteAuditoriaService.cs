using System.Text.Json;
using HairApp.Data;
using HairApp.Models;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    public static class AccionesAuditoriaCuenta
    {
        public const string AltaClientePresencial = "AltaClientePresencial";
        public const string AltaClienteUsuario = "AltaClienteUsuario";
        public const string BajaClienteVoluntaria = "BajaClienteVoluntaria";
        public const string BajaClienteAdministrativa = "BajaClienteAdministrativa";
        public const string RestablecimientoClienteVoluntario = "RestablecimientoClienteVoluntario";
        public const string ReactivacionClienteAdministrativa = "ReactivacionClienteAdministrativa";
        public const string IntentoRestablecimientoRechazado = "IntentoRestablecimientoRechazado";
        public const string ModificacionPerfilCliente = "ModificacionPerfilCliente";
        public const string CambioCorreoCliente = "CambioCorreoCliente";
        public const string VinculacionClientePresencial = "VinculacionClientePresencial";
        public const string AltaResena = "AltaResena";

        public static readonly string[] AccionesCambioEstadoCuenta =
        [
            BajaClienteVoluntaria,
            BajaClienteAdministrativa,
            RestablecimientoClienteVoluntario,
            ReactivacionClienteAdministrativa,
            // Compatibilidad defensiva con eventos administrativos previos del módulo de Clientes:
            "BajaLogicaCliente",
            "ReactivacionCliente"
        ];
    }

    public class EventoCicloVidaCuentaPayload
    {
        public int Version { get; set; } = 1;
        public int IdUsuarioAfectado { get; set; }
        public int IdClienteAfectado { get; set; }
        public string? EstadoAnterior { get; set; }
        public string? EstadoNuevo { get; set; }
        public string Motivo { get; set; } = string.Empty;
        public int? DiasRestablecimiento { get; set; }
        public string? Origen { get; set; }
    }

    public class ElegibilidadRestablecimientoVm
    {
        public bool Elegible { get; set; }
        public string MotivoRechazo { get; set; } = string.Empty;
        public bool RequiereAdministrador { get; set; }
        public DateTime? FechaBajaUtc { get; set; }
        public DateTime? FechaLimiteUtc { get; set; }
        public int DiasRestablecimientoAplicados { get; set; }
    }

    /// <summary>
    /// Centraliza la escritura estructurada (JSON en Auditoria.Descripcion) y evaluación cronológica
    /// del ciclo de vida de cuentas de clientes, antigüedad y fecha confiable de finalización de turnos.
    /// </summary>
    public class CuentaClienteAuditoriaService
    {
        private static readonly JsonSerializerOptions JsonOpts = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly ApplicationDbContext _context;
        private readonly AuditoriaService _auditoriaService;

        public CuentaClienteAuditoriaService(
            ApplicationDbContext context,
            AuditoriaService auditoriaService)
        {
            _context = context;
            _auditoriaService = auditoriaService;
        }

        public void AgregarEventoSinGuardar(
            int? idUsuarioActor,
            string tipoAccion,
            EventoCicloVidaCuentaPayload payload,
            string resultado = ResultadosAuditoria.Exito)
        {
            var json = JsonSerializer.Serialize(payload, JsonOpts);
            _auditoriaService.AgregarSinGuardar(
                idUsuarioActor is > 0 ? idUsuarioActor : null,
                tipoAccion,
                "Cliente",
                resultado,
                json);
        }

        public static EventoCicloVidaCuentaPayload? IntentarLeerPayload(string? descripcion)
        {
            if (string.IsNullOrWhiteSpace(descripcion))
                return null;

            var trimmed = descripcion.Trim();
            if (!trimmed.StartsWith('{'))
                return null;

            try
            {
                return JsonSerializer.Deserialize<EventoCicloVidaCuentaPayload>(trimmed, JsonOpts);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static bool CoincideEventoEstadoCliente(Auditoria a, int idUsuario, int idCliente)
        {
            var payload = IntentarLeerPayload(a.Descripcion);
            if (payload != null)
            {
                return payload.IdUsuarioAfectado == idUsuario &&
                       (idCliente <= 0 || payload.IdClienteAfectado == idCliente);
            }

            // Respaldo para bajas/reactivaciones administrativas previas registradas antes de la auditoría JSON:
            if ((a.TipoAccion == "BajaLogicaCliente" || a.TipoAccion == "ReactivacionCliente") &&
                idCliente > 0 &&
                !string.IsNullOrWhiteSpace(a.Descripcion))
            {
                return a.Descripcion.Contains($"cliente #{idCliente} (", StringComparison.OrdinalIgnoreCase);
            }

            return false;
        }

        public async Task<ElegibilidadRestablecimientoVm> EvaluarElegibilidadRestablecimientoAsync(
            int idUsuario,
            int idCliente,
            DateTime? ahoraUtcOverride = null)
        {
            if (idUsuario <= 0 || idCliente <= 0)
            {
                return new ElegibilidadRestablecimientoVm
                {
                    Elegible = false,
                    RequiereAdministrador = true,
                    MotivoRechazo = "No existe información suficiente para identificar la cuenta. Comunicate con el administrador."
                };
            }

            var ahoraUtc = ahoraUtcOverride ?? DateTime.UtcNow;

            var usuario = await _context.Usuarios
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == idUsuario);

            if (usuario == null)
            {
                return new ElegibilidadRestablecimientoVm
                {
                    Elegible = false,
                    RequiereAdministrador = true,
                    MotivoRechazo = "La cuenta no existe."
                };
            }

            if (string.Equals(usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
            {
                return new ElegibilidadRestablecimientoVm
                {
                    Elegible = false,
                    RequiereAdministrador = false,
                    MotivoRechazo = "La cuenta ya se encuentra activa."
                };
            }

            var eventos = await _context.Auditorias
                .AsNoTracking()
                .Where(a => a.Resultado == ResultadosAuditoria.Exito &&
                            AccionesAuditoriaCuenta.AccionesCambioEstadoCuenta.Contains(a.TipoAccion))
                .OrderByDescending(a => a.FechaHora)
                .ThenByDescending(a => a.IdAuditoria)
                .ToListAsync();

            var ultimoEvento = eventos.FirstOrDefault(e => CoincideEventoEstadoCliente(e, idUsuario, idCliente));
            if (ultimoEvento == null)
            {
                return new ElegibilidadRestablecimientoVm
                {
                    Elegible = false,
                    RequiereAdministrador = true,
                    MotivoRechazo = "No se encontró registro auditable confiable sobre el origen de la baja. Comunicate con el administrador para habilitar tu cuenta."
                };
            }

            if (ultimoEvento.TipoAccion == AccionesAuditoriaCuenta.BajaClienteAdministrativa ||
                ultimoEvento.TipoAccion == "BajaLogicaCliente")
            {
                return new ElegibilidadRestablecimientoVm
                {
                    Elegible = false,
                    RequiereAdministrador = true,
                    MotivoRechazo = "Tu cuenta fue inhabilitada por la administración del salón y no puede restablecerse por autogestión. Comunicate con el administrador."
                };
            }

            if (ultimoEvento.TipoAccion != AccionesAuditoriaCuenta.BajaClienteVoluntaria)
            {
                return new ElegibilidadRestablecimientoVm
                {
                    Elegible = false,
                    RequiereAdministrador = true,
                    MotivoRechazo = "El historial del estado de tu cuenta es inconsistente con una baja voluntaria. Comunicate con el administrador."
                };
            }

            var payload = IntentarLeerPayload(ultimoEvento.Descripcion);
            if (payload == null ||
                payload.IdUsuarioAfectado != idUsuario ||
                payload.IdClienteAfectado != idCliente ||
                !payload.DiasRestablecimiento.HasValue ||
                payload.DiasRestablecimiento.Value <= 0)
            {
                return new ElegibilidadRestablecimientoVm
                {
                    Elegible = false,
                    RequiereAdministrador = true,
                    MotivoRechazo = "El registro de baja voluntaria está incompleto. Comunicate con el administrador."
                };
            }

            var dias = payload.DiasRestablecimiento.Value;
            var fechaBajaUtc = DateTime.SpecifyKind(ultimoEvento.FechaHora, DateTimeKind.Utc);
            var fechaLimiteUtc = fechaBajaUtc.AddDays(dias);

            if (ahoraUtc > fechaLimiteUtc)
            {
                return new ElegibilidadRestablecimientoVm
                {
                    Elegible = false,
                    RequiereAdministrador = true,
                    FechaBajaUtc = fechaBajaUtc,
                    FechaLimiteUtc = fechaLimiteUtc,
                    DiasRestablecimientoAplicados = dias,
                    MotivoRechazo = $"El plazo de {dias} días para restablecer tu cuenta voluntariamente venció el {AgendaPeluqueroService.ConvertirUtcASalonLocal(fechaLimiteUtc):dd/MM/yyyy}. Comunicate con el administrador."
                };
            }

            return new ElegibilidadRestablecimientoVm
            {
                Elegible = true,
                RequiereAdministrador = false,
                FechaBajaUtc = fechaBajaUtc,
                FechaLimiteUtc = fechaLimiteUtc,
                DiasRestablecimientoAplicados = dias
            };
        }

        public async Task<(DateTime? FechaAltaPresencialUtc, DateTime? FechaAltaUsuarioWebUtc)> ObtenerAntiguedadClienteAsync(
            int idUsuario,
            int idCliente)
        {
            if (idUsuario <= 0 || idCliente <= 0)
                return (null, null);

            string[] accionesAlta =
            [
                AccionesAuditoriaCuenta.AltaClientePresencial,
                AccionesAuditoriaCuenta.AltaClienteUsuario,
                AccionesAuditoriaCuenta.VinculacionClientePresencial,
                "AltaCliente"
            ];

            var logs = await _context.Auditorias
                .AsNoTracking()
                .Where(a => a.Resultado == ResultadosAuditoria.Exito && accionesAlta.Contains(a.TipoAccion))
                .OrderBy(a => a.FechaHora)
                .ThenBy(a => a.IdAuditoria)
                .ToListAsync();

            DateTime? presencialUtc = null;
            DateTime? usuarioWebUtc = null;

            foreach (var log in logs)
            {
                var p = IntentarLeerPayload(log.Descripcion);
                if (p != null)
                {
                    if (p.IdClienteAfectado != idCliente)
                        continue;

                    if (log.TipoAccion == AccionesAuditoriaCuenta.AltaClientePresencial && presencialUtc == null)
                    {
                        presencialUtc = DateTime.SpecifyKind(log.FechaHora, DateTimeKind.Utc);
                    }
                    else if ((log.TipoAccion == AccionesAuditoriaCuenta.AltaClienteUsuario ||
                              log.TipoAccion == AccionesAuditoriaCuenta.VinculacionClientePresencial) &&
                             p.IdUsuarioAfectado == idUsuario &&
                             usuarioWebUtc == null)
                    {
                        usuarioWebUtc = DateTime.SpecifyKind(log.FechaHora, DateTimeKind.Utc);
                    }
                }
                else if (log.TipoAccion == "AltaCliente" &&
                         presencialUtc == null &&
                         !string.IsNullOrWhiteSpace(log.Descripcion) &&
                         log.Descripcion.Contains($"cliente #{idCliente} (", StringComparison.OrdinalIgnoreCase))
                {
                    presencialUtc = DateTime.SpecifyKind(log.FechaHora, DateTimeKind.Utc);
                }
            }

            return (presencialUtc, usuarioWebUtc);
        }

        public async Task<DateTime?> ObtenerFechaFinalizacionTurnoAsync(int idTurno)
        {
            if (idTurno <= 0)
                return null;

            var ventaFecha = await _context.VentasTurno
                .AsNoTracking()
                .Where(v => v.IdTurno == idTurno && v.Estado != EstadosVentaTurno.Anulada)
                .OrderByDescending(v => v.FechaHora)
                .ThenByDescending(v => v.IdVentaTurno)
                .Select(v => (DateTime?)v.FechaHora)
                .FirstOrDefaultAsync();

            if (ventaFecha.HasValue)
                return DateTime.SpecifyKind(ventaFecha.Value, DateTimeKind.Utc);

            var audFin = await _context.Auditorias
                .AsNoTracking()
                .Where(a => a.Resultado == ResultadosAuditoria.Exito &&
                            a.TipoAccion == "Finalizacion" &&
                            a.EntidadAfectada == "Turno" &&
                            a.Descripcion != null &&
                            a.Descripcion.Contains($"turno #{idTurno} "))
                .OrderByDescending(a => a.FechaHora)
                .ThenByDescending(a => a.IdAuditoria)
                .Select(a => (DateTime?)a.FechaHora)
                .FirstOrDefaultAsync();

            return audFin.HasValue ? DateTime.SpecifyKind(audFin.Value, DateTimeKind.Utc) : null;
        }
    }
}

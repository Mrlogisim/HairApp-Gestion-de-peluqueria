using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.Options;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HairApp.Services
{
    /// <summary>
    /// Gestiona las reseñas de clientes autenticados reutilizando la entidad existente <see cref="Reseña"/>,
    /// con bloqueo transaccional en PostgreSQL para impedir duplicados concurrentes y control de plazo auditable.
    /// </summary>
    public class ResenaService
    {
        private readonly ApplicationDbContext _context;
        private readonly CuentaClienteAuditoriaService _cuentaAuditoria;
        private readonly AuditoriaService _auditoriaService;
        private readonly AutogestionClientesOptions _options;

        public ResenaService(
            ApplicationDbContext context,
            CuentaClienteAuditoriaService cuentaAuditoria,
            AuditoriaService auditoriaService,
            IOptions<AutogestionClientesOptions> options)
        {
            _context = context;
            _cuentaAuditoria = cuentaAuditoria;
            _auditoriaService = auditoriaService;
            _options = options.Value ?? new AutogestionClientesOptions();
        }

        private static string? NormalizarComentario(string? comentario)
        {
            if (string.IsNullOrWhiteSpace(comentario))
                return null;
            return Regex.Replace(comentario.Trim(), @"\s+", " ");
        }

        private async Task AdquirirLockTurnoResenaAsync(int idTurno)
        {
            if (_context.Database.IsNpgsql())
            {
                var lockKey = (5L << 56) | (uint)idTurno;
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})");
            }
        }

        public async Task<MisResenasPaginaVm> ObtenerMisResenasAsync(int idCliente, int? preseleccionarTurnoId = null)
        {
            var dias = _options.DiasParaResenarTurno > 0 ? _options.DiasParaResenarTurno : 30;
            var maxLen = _options.LongitudMaximaComentarioResena > 0 ? _options.LongitudMaximaComentarioResena : 500;
            var hoyLocal = DateOnly.FromDateTime(AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow));

            var realizadasRows = await _context.Reseñas
                .AsNoTracking()
                .Where(r => r.Turno != null && r.Turno.IdCliente == idCliente)
                .Include(r => r.Turno!)
                    .ThenInclude(t => t.Detalles!)
                        .ThenInclude(d => d.Servicio)
                .Include(r => r.Turno!)
                    .ThenInclude(t => t.Detalles!)
                        .ThenInclude(d => d.Peluquero!)
                            .ThenInclude(p => p.Usuario)
                .OrderByDescending(r => r.IdReseña)
                .ToListAsync();

            var realizadas = new List<ResenaItemVm>(realizadasRows.Count);
            foreach (var r in realizadasRows)
            {
                var finUtc = await _cuentaAuditoria.ObtenerFechaFinalizacionTurnoAsync(r.IdTurno);
                realizadas.Add(new ResenaItemVm
                {
                    IdResena = r.IdReseña,
                    IdTurno = r.IdTurno,
                    FechaTurno = r.Turno!.Fecha,
                    HoraInicio = r.Turno.Hora_Inicio,
                    Calificacion = r.Calificacion,
                    Comentario = r.Comentario,
                    Servicios = (r.Turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                        .Select(d => d.Servicio?.Nombre)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Select(n => n!)
                        .Distinct()
                        .ToList(),
                    Profesionales = (r.Turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                        .Select(d => d.Peluquero?.Usuario != null ? $"{d.Peluquero.Usuario.Nombre} {d.Peluquero.Usuario.Apellido}".Trim() : null)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Select(n => n!)
                        .Distinct()
                        .ToList(),
                    FechaFinalizacionLocal = finUtc.HasValue
                        ? AgendaPeluqueroService.ConvertirUtcASalonLocal(finUtc.Value)
                        : null
                });
            }

            var concluidosSinResena = await _context.Turnos
                .AsNoTracking()
                .Where(t => t.IdCliente == idCliente &&
                            (t.Estado == EstadosTurno.Concluido || t.Estado == EstadosTurno.ConcluidoConTardanza) &&
                            !t.Reseñas!.Any())
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .OrderByDescending(t => t.Fecha)
                .ThenByDescending(t => t.Hora_Inicio)
                .ToListAsync();

            var pendientes = new List<TurnoPendienteResenaVm>();
            var noElegibles = new List<TurnoPendienteResenaVm>();

            foreach (var t in concluidosSinResena)
            {
                var finUtc = await _cuentaAuditoria.ObtenerFechaFinalizacionTurnoAsync(t.Id_Turno);
                var servicios = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Servicio?.Nombre)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n!)
                    .Distinct()
                    .ToList();
                var profesionales = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Peluquero?.Usuario != null ? $"{d.Peluquero.Usuario.Nombre} {d.Peluquero.Usuario.Apellido}".Trim() : null)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Select(n => n!)
                    .Distinct()
                    .ToList();

                if (!finUtc.HasValue)
                {
                    noElegibles.Add(new TurnoPendienteResenaVm
                    {
                        IdTurno = t.Id_Turno,
                        Fecha = t.Fecha,
                        HoraInicio = t.Hora_Inicio,
                        HoraFin = t.Hora_Fin,
                        Estado = t.Estado,
                        Servicios = servicios,
                        Profesionales = profesionales,
                        MotivoNoHabilitado = "Sin fecha de finalización registrada para validar el plazo."
                    });
                    continue;
                }

                var finLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(finUtc.Value);
                var limite = DateOnly.FromDateTime(finLocal).AddDays(dias);
                if (hoyLocal > limite)
                {
                    noElegibles.Add(new TurnoPendienteResenaVm
                    {
                        IdTurno = t.Id_Turno,
                        Fecha = t.Fecha,
                        HoraInicio = t.Hora_Inicio,
                        HoraFin = t.Hora_Fin,
                        Estado = t.Estado,
                        Servicios = servicios,
                        Profesionales = profesionales,
                        FechaFinalizacionLocal = finLocal,
                        FechaLimiteResenaLocal = limite,
                        MotivoNoHabilitado = $"El plazo de {dias} días para reseñar venció el {limite:dd/MM/yyyy}."
                    });
                    continue;
                }

                pendientes.Add(new TurnoPendienteResenaVm
                {
                    IdTurno = t.Id_Turno,
                    Fecha = t.Fecha,
                    HoraInicio = t.Hora_Inicio,
                    HoraFin = t.Hora_Fin,
                    Estado = t.Estado,
                    Servicios = servicios,
                    Profesionales = profesionales,
                    FechaFinalizacionLocal = finLocal,
                    FechaLimiteResenaLocal = limite
                });
            }

            return new MisResenasPaginaVm
            {
                Realizadas = realizadas,
                PendientesResena = pendientes,
                ConcluidosNoElegibles = noElegibles,
                DiasParaResenar = dias,
                LongitudMaximaComentario = maxLen,
                Input = new CrearResenaDto
                {
                    IdTurno = preseleccionarTurnoId ?? pendientes.FirstOrDefault()?.IdTurno ?? 0,
                    Calificacion = 5
                }
            };
        }

        public async Task<ServiceResult<Reseña>> CrearResenaAsync(
            CrearResenaDto dto,
            int idUsuarioCliente,
            int idCliente,
            DateTime? ahoraUtcOverride = null)
        {
            if (dto == null || dto.IdTurno <= 0 || idUsuarioCliente <= 0 || idCliente <= 0)
                return ServiceResult<Reseña>.Fail("Datos inválidos para registrar la reseña.");

            if (dto.Calificacion < 1 || dto.Calificacion > 5)
                return ServiceResult<Reseña>.Fail("La calificación debe estar comprendida entre 1 y 5 estrellas.", nameof(dto.Calificacion));

            var maxLen = _options.LongitudMaximaComentarioResena > 0 ? _options.LongitudMaximaComentarioResena : 500;
            var comentario = NormalizarComentario(dto.Comentario);
            if (comentario != null && comentario.Length > maxLen)
                return ServiceResult<Reseña>.Fail($"El comentario no puede superar los {maxLen} caracteres.", nameof(dto.Comentario));

            var dias = _options.DiasParaResenarTurno > 0 ? _options.DiasParaResenarTurno : 30;
            var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(ahoraUtcOverride ?? DateTime.UtcNow);
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLockTurnoResenaAsync(dto.IdTurno);

                var turno = await _context.Turnos
                    .AsNoTracking()
                    .FirstOrDefaultAsync(t => t.Id_Turno == dto.IdTurno);

                if (turno == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Reseña>.Fail("El turno indicado no existe.");
                }

                if (turno.IdCliente != idCliente)
                {
                    await tx.RollbackAsync();
                    await _auditoriaService.RegistrarAsync(
                        idUsuarioCliente,
                        "AccesoDenegado",
                        "Reseña",
                        ResultadosAuditoria.Error,
                        $"Intento no autorizado de reseñar turno ajeno #{dto.IdTurno} por cliente #{idCliente}.");
                    return ServiceResult<Reseña>.Fail("No tenés permisos para reseñar este turno.");
                }

                if (!EstadosTurno.EsFinalizado(turno.Estado))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Reseña>.Fail("Solo podés reseñar turnos que hayan sido efectivamente atendidos y concluidos.");
                }

                var yaResenado = await _context.Reseñas.AnyAsync(r => r.IdTurno == dto.IdTurno);
                if (yaResenado)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Reseña>.Fail("Este turno ya cuenta con una reseña registrada.");
                }

                var fechaFinUtc = await _cuentaAuditoria.ObtenerFechaFinalizacionTurnoAsync(dto.IdTurno);
                if (!fechaFinUtc.HasValue)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Reseña>.Fail("No existe una fecha de finalización auditable para habilitar la reseña de este turno.");
                }

                var fechaFinLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(fechaFinUtc.Value);
                var fechaLimite = DateOnly.FromDateTime(fechaFinLocal).AddDays(dias);
                if (hoyLocal > fechaLimite)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Reseña>.Fail($"El plazo de {dias} días para reseñar este turno venció el {fechaLimite:dd/MM/yyyy}.");
                }

                var resena = new Reseña
                {
                    IdTurno = dto.IdTurno,
                    Calificacion = dto.Calificacion,
                    Comentario = comentario
                };

                _context.Reseñas.Add(resena);
                await _context.SaveChangesAsync();

                _auditoriaService.AgregarSinGuardar(
                    idUsuarioCliente,
                    AccionesAuditoriaCuenta.AltaResena,
                    "Reseña",
                    ResultadosAuditoria.Exito,
                    $"Alta de reseña #{resena.IdReseña} para turno #{dto.IdTurno} (Cliente #{idCliente}, Calificación: {resena.Calificacion}/5).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Reseña>.Ok(resena, "¡Gracias! Tu reseña fue registrada correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Reseña>.Fail("No se pudo registrar la reseña. Verificá que no se haya enviado duplicada.");
            }
        }
    }
}

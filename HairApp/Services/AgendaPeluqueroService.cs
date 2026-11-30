using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    public class AgendaPeluqueroService
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditoriaService _auditoriaService;
        private static readonly TimeZoneInfo SalonTimeZone = ResolverZonaHorariaSalon();

        public AgendaPeluqueroService(ApplicationDbContext context, AuditoriaService auditoriaService)
        {
            _context = context;
            _auditoriaService = auditoriaService;
        }

        private static TimeZoneInfo ResolverZonaHorariaSalon()
        {
            foreach (var tzId in new[] { "Argentina Standard Time", "America/Argentina/Buenos_Aires" })
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(tzId);
                }
                catch (TimeZoneNotFoundException)
                {
                }
                catch (InvalidTimeZoneException)
                {
                }
            }
            return TimeZoneInfo.Local;
        }

        public static DateTime ConvertirSalonLocalAUtc(DateTime fechaHora)
        {
            return fechaHora.Kind switch
            {
                DateTimeKind.Utc => fechaHora,
                DateTimeKind.Local => fechaHora.ToUniversalTime(),
                _ => TimeZoneInfo.ConvertTimeToUtc(
                    DateTime.SpecifyKind(fechaHora, DateTimeKind.Unspecified),
                    SalonTimeZone)
            };
        }

        public static DateTime ConvertirUtcASalonLocal(DateTime fechaHoraUtc)
        {
            var utc = fechaHoraUtc.Kind == DateTimeKind.Utc
                ? fechaHoraUtc
                : DateTime.SpecifyKind(fechaHoraUtc, DateTimeKind.Utc);
            return TimeZoneInfo.ConvertTimeFromUtc(utc, SalonTimeZone);
        }

        public static DateTime CombinarSalonLocalAUtc(DateOnly fecha, TimeOnly hora)
        {
            var local = DateTime.SpecifyKind(fecha.ToDateTime(hora), DateTimeKind.Unspecified);
            return ConvertirSalonLocalAUtc(local);
        }

        private static int? NormalizarUsuarioAuditoria(int? idUsuario) =>
            idUsuario is > 0 ? idUsuario : null;

        private static string NormalizarTexto(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return string.Empty;
            return Regex.Replace(texto.Trim(), @"\s+", " ");
        }

        private static string? NormalizarEstado(string? estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
                return EstadosRegistro.Activo;

            var trimmed = estado.Trim();
            if (string.Equals(trimmed, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                return EstadosRegistro.Activo;
            if (string.Equals(trimmed, EstadosRegistro.Inactivo, StringComparison.OrdinalIgnoreCase))
                return EstadosRegistro.Inactivo;

            return null;
        }

        public static DateOnly ObtenerFechaFinEfectivaLocal(DateTime fechaHoraLocal)
        {
            return fechaHoraLocal.TimeOfDay == TimeSpan.Zero
                ? DateOnly.FromDateTime(fechaHoraLocal.AddTicks(-1))
                : DateOnly.FromDateTime(fechaHoraLocal);
        }

        public async Task<ServiceResult> ValidarVigenciaAgendaAsync(
            int idPeluquero,
            DateOnly fechaDesde,
            DateOnly? fechaHasta,
            string? estadoRaw,
            int idAgendaExcluir = 0,
            bool esNuevaAgenda = true,
            DateOnly? fechaDesdeOriginal = null,
            DateOnly? fechaHastaOriginal = null)
        {
            var estado = NormalizarEstado(estadoRaw);
            if (estado == null)
                return ServiceResult.Fail("El estado indicado para la agenda no es válido (valores permitidos: Activo o Inactivo).", "Estado");

            var hoyLocal = DateOnly.FromDateTime(ConvertirUtcASalonLocal(DateTime.UtcNow));

            if (fechaDesde == default)
                return ServiceResult.Fail("La fecha de inicio de vigencia de la agenda es obligatoria.", "FechaDesde");

            if (esNuevaAgenda)
            {
                if (fechaDesde < hoyLocal)
                {
                    return ServiceResult.Fail(
                        "Una agenda nueva no puede comenzar en una fecha anterior a la actual.",
                        "FechaDesde");
                }

                if (!fechaHasta.HasValue)
                {
                    return ServiceResult.Fail(
                        "La fecha de finalización de la agenda es obligatoria.",
                        "FechaHasta");
                }
            }
            else if (!fechaHasta.HasValue && fechaHastaOriginal.HasValue)
            {
                return ServiceResult.Fail(
                    "La fecha de finalización de la agenda es obligatoria.",
                    "FechaHasta");
            }

            if (fechaHasta.HasValue)
            {
                if (fechaHasta.Value < fechaDesde)
                {
                    return ServiceResult.Fail(
                        "La fecha de finalización no puede ser anterior a la fecha de inicio.",
                        "FechaHasta");
                }

                if (fechaHasta.Value > fechaDesde.AddYears(1))
                {
                    return ServiceResult.Fail(
                        "La duración máxima permitida para una agenda es de un año calendario.",
                        "FechaHasta");
                }
            }

            if (estado == EstadosRegistro.Activo && idPeluquero > 0)
            {
                var agendasActivas = await _context.AgendasPeluquero
                    .AsNoTracking()
                    .Where(a => a.IdPeluquero == idPeluquero &&
                                a.IdAgenda != idAgendaExcluir &&
                                a.Estado == EstadosRegistro.Activo)
                    .Select(a => new { a.IdAgenda, a.FechaDesde, a.FechaHasta })
                    .ToListAsync();

                var nuevoFin = fechaHasta ?? DateOnly.MaxValue;
                var conflicto = agendasActivas.FirstOrDefault(a =>
                {
                    var otroFin = a.FechaHasta ?? DateOnly.MaxValue;
                    return fechaDesde <= otroFin && a.FechaDesde <= nuevoFin;
                });

                if (conflicto != null)
                {
                    return ServiceResult.Fail(
                        $"El período de vigencia se superpone con otra agenda activa existente (#{conflicto.IdAgenda}: {conflicto.FechaDesde:dd/MM/yyyy} - {(conflicto.FechaHasta?.ToString("dd/MM/yyyy") ?? "Abierta")}).");
                }
            }

            return ServiceResult.Ok("Vigencia válida.");
        }

        public (ServiceResult? Error, List<(int IdHorarioDetalle, short DiaSemana, string TipoTurno, TimeOnly HoraInicio, TimeOnly HoraFin)> HorariosValidados)
            ValidarSolapamientosHorarios(
                IReadOnlyCollection<HorarioSemanalInputDto>? horariosRaw,
                bool exigirAlMenosUno = true)
        {
            var lista = (horariosRaw ?? Array.Empty<HorarioSemanalInputDto>()).ToList();
            if (lista.Count == 0)
            {
                if (exigirAlMenosUno)
                {
                    return (
                        ServiceResult.Fail("Debe configurar una agenda laboral con al menos un día y horario semanal para dar de alta al peluquero."),
                        new());
                }
                return (null, new());
            }

            var validados = new List<(int IdHorarioDetalle, short DiaSemana, string TipoTurno, TimeOnly HoraInicio, TimeOnly HoraFin)>();
            foreach (var h in lista)
            {
                if (!DiasSemanaIso.EsValido(h.DiaSemana))
                    return (ServiceResult.Fail($"El día de la semana ({h.DiaSemana}) no es válido."), new());

                var tipoNorm = TiposTurnoHorario.Normalizar(h.TipoTurno);
                if (tipoNorm == null)
                    return (ServiceResult.Fail($"El tipo de turno '{h.TipoTurno}' no es válido."), new());

                if (h.HoraFin <= h.HoraInicio)
                {
                    return (
                        ServiceResult.Fail("El rango de fechas u horarios ingresado no es válido; la fecha u hora de fin debe ser posterior a la de inicio."),
                        new());
                }

                validados.Add((h.IdHorarioDetalle, h.DiaSemana, tipoNorm, h.HoraInicio, h.HoraFin));
            }

            foreach (var grupoDia in validados.GroupBy(x => x.DiaSemana))
            {
                var ordenados = grupoDia.OrderBy(x => x.HoraInicio).ThenBy(x => x.HoraFin).ToList();
                for (int i = 1; i < ordenados.Count; i++)
                {
                    if (ordenados[i].HoraInicio < ordenados[i - 1].HoraFin)
                    {
                        return (
                            ServiceResult.Fail($"Los horarios ingresados para el mismo día presentan superposición ({DiasSemanaIso.Nombre(grupoDia.Key)})."),
                            new());
                    }
                }
            }

            return (null, validados);
        }

        public (ServiceResult? Error, List<(DateTime DesdeUtc, DateTime HastaUtc, string Motivo)> ExcepcionesValidadas)
            ValidarExcepcionesIniciales(
                DateOnly agendaFechaDesde,
                DateOnly? agendaFechaHasta,
                IReadOnlyCollection<ExcepcionHorarioInputDto>? excepcionesRaw)
        {
            var lista = (excepcionesRaw ?? Array.Empty<ExcepcionHorarioInputDto>())
                .Where(e => !string.IsNullOrWhiteSpace(e.Motivo) || e.FechaDesde != default || e.FechaHasta != default)
                .ToList();

            var validas = new List<(DateTime DesdeUtc, DateTime HastaUtc, string Motivo)>();
            var finAgenda = agendaFechaHasta ?? DateOnly.MaxValue;

            foreach (var ex in lista)
            {
                var motivo = NormalizarTexto(ex.Motivo);
                if (string.IsNullOrEmpty(motivo) || ex.FechaDesde == default || ex.FechaHasta == default)
                    return (ServiceResult.Fail("Por favor, complete todos los campos obligatorios de la excepción."), new());

                if (motivo.Length > 150)
                    return (ServiceResult.Fail("El motivo de la excepción no puede superar los 150 caracteres."), new());

                var desdeUtc = ConvertirSalonLocalAUtc(ex.FechaDesde);
                var hastaUtc = ConvertirSalonLocalAUtc(ex.FechaHasta);

                if (hastaUtc <= desdeUtc)
                {
                    return (
                        ServiceResult.Fail("El rango ingresado no es válido o se encuentra fuera de la vigencia de la agenda del profesional."),
                        new());
                }

                var localDesdeDate = DateOnly.FromDateTime(ConvertirUtcASalonLocal(desdeUtc));
                var localHastaDate = ObtenerFechaFinEfectivaLocal(ConvertirUtcASalonLocal(hastaUtc));
                if (localDesdeDate < agendaFechaDesde || localHastaDate > finAgenda)
                {
                    return (
                        ServiceResult.Fail("El rango ingresado no es válido o se encuentra fuera de la vigencia de la agenda del profesional."),
                        new());
                }

                if (validas.Any(v => v.DesdeUtc < hastaUtc && desdeUtc < v.HastaUtc))
                    return (ServiceResult.Fail("Las excepciones horarias iniciales ingresadas presentan superposición entre sí."), new());

                validas.Add((desdeUtc, hastaUtc, motivo));
            }

            return (null, validas);
        }

        internal async Task<ServiceResult<AgendaPeluquero>> CrearAgendaEnTransaccionActualAsync(
            int idPeluquero,
            DateOnly fechaDesde,
            DateOnly? fechaHasta,
            string? estadoRaw,
            IReadOnlyCollection<HorarioSemanalInputDto>? horariosRaw,
            IReadOnlyCollection<ExcepcionHorarioInputDto>? excepcionesInicialesRaw,
            bool exigirAlMenosUnHorario = true)
        {
            var validVigencia = await ValidarVigenciaAgendaAsync(
                idPeluquero,
                fechaDesde,
                fechaHasta,
                estadoRaw,
                esNuevaAgenda: true);
            if (!validVigencia.Succeeded)
                return ServiceResult<AgendaPeluquero>.Fail(validVigencia.Message);

            var estadoNorm = NormalizarEstado(estadoRaw) ?? EstadosRegistro.Activo;
            var validHorarios = ValidarSolapamientosHorarios(
                horariosRaw,
                exigirAlMenosUno: exigirAlMenosUnHorario || estadoNorm == EstadosRegistro.Activo);
            if (validHorarios.Error != null)
                return ServiceResult<AgendaPeluquero>.Fail(validHorarios.Error.Message);

            var validExcepciones = ValidarExcepcionesIniciales(fechaDesde, fechaHasta, excepcionesInicialesRaw);
            if (validExcepciones.Error != null)
                return ServiceResult<AgendaPeluquero>.Fail(validExcepciones.Error.Message);

            var agenda = new AgendaPeluquero
            {
                IdPeluquero = idPeluquero,
                FechaDesde = fechaDesde,
                FechaHasta = fechaHasta,
                Estado = estadoNorm
            };

            _context.AgendasPeluquero.Add(agenda);
            await _context.SaveChangesAsync();

            foreach (var h in validHorarios.HorariosValidados)
            {
                _context.HorariosSemanalDetalle.Add(new HorarioSemanalDetalle
                {
                    IdAgenda = agenda.IdAgenda,
                    DiaSemana = h.DiaSemana,
                    TipoTurno = h.TipoTurno,
                    HoraInicio = h.HoraInicio,
                    HoraFin = h.HoraFin
                });
            }

            foreach (var ex in validExcepciones.ExcepcionesValidadas)
            {
                _context.ExcepcionesHorario.Add(new ExcepcionHorario
                {
                    IdAgenda = agenda.IdAgenda,
                    FechaDesde = ex.DesdeUtc,
                    FechaHasta = ex.HastaUtc,
                    Motivo = ex.Motivo
                });
            }

            await _context.SaveChangesAsync();
            return ServiceResult<AgendaPeluquero>.Ok(agenda, "Agenda creada correctamente.");
        }

        private static AgendaPeluqueroResumenVm MapearResumenAgenda(AgendaPeluquero a, DateOnly hoyLocal)
        {
            var situacion = SituacionTemporalAgenda.Calcular(a.Estado, a.FechaDesde, a.FechaHasta, hoyLocal);
            return new AgendaPeluqueroResumenVm
            {
                IdAgenda = a.IdAgenda,
                IdPeluquero = a.IdPeluquero,
                FechaDesde = a.FechaDesde,
                FechaHasta = a.FechaHasta,
                Estado = a.Estado,
                SituacionTemporal = situacion,
                EstaVigenteHoy = situacion == SituacionTemporalAgenda.Vigente,
                HorariosSemanales = (a.HorariosSemanales ?? Enumerable.Empty<HorarioSemanalDetalle>())
                    .OrderBy(h => h.DiaSemana)
                    .ThenBy(h => h.HoraInicio)
                    .Select(h => new HorarioSemanalItemVm
                    {
                        IdHorarioDetalle = h.IdHorarioDetalle,
                        DiaSemana = h.DiaSemana,
                        DiaNombre = DiasSemanaIso.Nombre(h.DiaSemana),
                        TipoTurno = h.TipoTurno,
                        HoraInicio = h.HoraInicio,
                        HoraFin = h.HoraFin
                    })
                    .ToList(),
                Excepciones = (a.Excepciones ?? Enumerable.Empty<ExcepcionHorario>())
                    .OrderBy(e => e.FechaDesde)
                    .Select(e => new ExcepcionHorarioItemVm
                    {
                        IdExcepcion = e.IdExcepcion,
                        IdAgenda = e.IdAgenda,
                        FechaDesdeUtc = e.FechaDesde,
                        FechaHastaUtc = e.FechaHasta,
                        FechaDesdeLocal = ConvertirUtcASalonLocal(e.FechaDesde),
                        FechaHastaLocal = ConvertirUtcASalonLocal(e.FechaHasta),
                        Motivo = e.Motivo
                    })
                    .ToList()
            };
        }

        public async Task<AgendaPeluqueroResumenVm?> ObtenerAgendaPorIdAsync(int idAgenda, int? idPeluqueroEsperado = null)
        {
            if (idAgenda <= 0)
                return null;

            var hoyLocal = DateOnly.FromDateTime(ConvertirUtcASalonLocal(DateTime.UtcNow));

            var agenda = await _context.AgendasPeluquero
                .AsNoTracking()
                .Include(a => a.HorariosSemanales)
                .Include(a => a.Excepciones)
                .FirstOrDefaultAsync(a => a.IdAgenda == idAgenda);

            if (agenda == null)
                return null;

            if (idPeluqueroEsperado.HasValue && idPeluqueroEsperado.Value > 0 && agenda.IdPeluquero != idPeluqueroEsperado.Value)
                return null;

            return MapearResumenAgenda(agenda, hoyLocal);
        }

        public async Task<List<AgendaPeluqueroResumenVm>> ObtenerAgendaPeluqueroAsync(int idPeluquero)
        {
            if (idPeluquero <= 0)
                return new List<AgendaPeluqueroResumenVm>();

            var hoyLocal = DateOnly.FromDateTime(ConvertirUtcASalonLocal(DateTime.UtcNow));

            var agendas = await _context.AgendasPeluquero
                .AsNoTracking()
                .Where(a => a.IdPeluquero == idPeluquero)
                .Include(a => a.HorariosSemanales)
                .Include(a => a.Excepciones)
                .ToListAsync();

            static int PrioridadSituacion(string s) => s switch
            {
                SituacionTemporalAgenda.Vigente => 0,
                SituacionTemporalAgenda.Programada => 1,
                SituacionTemporalAgenda.Finalizada => 2,
                _ => 3
            };

            return agendas
                .Select(a => MapearResumenAgenda(a, hoyLocal))
                .OrderBy(a => PrioridadSituacion(a.SituacionTemporal))
                .ThenByDescending(a => a.FechaDesde)
                .ThenByDescending(a => a.IdAgenda)
                .ToList();
        }

        public async Task<ServiceResult<AgendaPeluquero>> CrearAgendaAsync(AgendaCrearDto dto, int? idUsuarioAdmin = null)
        {
            var peluquero = await _context.Peluqueros
                .AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == dto.IdPeluquero);
            if (peluquero == null)
                return ServiceResult<AgendaPeluquero>.Fail("El peluquero indicado no existe.");

            var validVigencia = await ValidarVigenciaAgendaAsync(
                dto.IdPeluquero,
                dto.FechaDesde,
                dto.FechaHasta,
                dto.Estado,
                esNuevaAgenda: true);
            if (!validVigencia.Succeeded)
                return ServiceResult<AgendaPeluquero>.Fail(validVigencia.Message);

            var estadoNorm = NormalizarEstado(dto.Estado) ?? EstadosRegistro.Activo;
            var validHorarios = ValidarSolapamientosHorarios(
                dto.Horarios,
                exigirAlMenosUno: estadoNorm == EstadosRegistro.Activo);
            if (validHorarios.Error != null)
                return ServiceResult<AgendaPeluquero>.Fail(validHorarios.Error.Message);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var res = await CrearAgendaEnTransaccionActualAsync(
                    dto.IdPeluquero,
                    dto.FechaDesde,
                    dto.FechaHasta,
                    dto.Estado,
                    dto.Horarios,
                    null,
                    exigirAlMenosUnHorario: estadoNorm == EstadosRegistro.Activo);

                if (!res.Succeeded || res.Data == null)
                {
                    await tx.RollbackAsync();
                    return res;
                }

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Alta",
                    "AgendaPeluquero",
                    ResultadosAuditoria.Exito,
                    $"Alta de agenda #{res.Data.IdAgenda} para peluquero #{dto.IdPeluquero} (Vigencia: {dto.FechaDesde:yyyy-MM-dd} a {(dto.FechaHasta?.ToString("yyyy-MM-dd") ?? "Abierta")}, Bloques: {validHorarios.HorariosValidados.Count}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return res;
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<AgendaPeluquero>.Fail("No se pudo registrar la agenda laboral.");
            }
        }

        private async Task<string?> ValidarConflictosTurnosFuturosAgendaAsync(
            int idPeluquero,
            int idAgendaModificada,
            DateOnly nuevaDesde,
            DateOnly? nuevaHasta,
            string nuevoEstado,
            IReadOnlyCollection<(int IdHorarioDetalle, short DiaSemana, string TipoTurno, TimeOnly HoraInicio, TimeOnly HoraFin)> nuevosHorarios)
        {
            var ahoraLocal = ConvertirUtcASalonLocal(DateTime.UtcNow);
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var horaActualLocal = TimeOnly.FromDateTime(ahoraLocal);

            var turnosFuturos = await _context.TurnoDetalles
                .AsNoTracking()
                .Where(td => td.Id_Peluquero == idPeluquero &&
                             td.Turno != null &&
                             (td.Turno.Estado == EstadosTurno.Reservado ||
                              td.Turno.Estado == EstadosTurno.Confirmado ||
                              td.Turno.Estado == EstadosTurno.EnProceso) &&
                             (td.Turno.Fecha > hoyLocal ||
                              (td.Turno.Fecha == hoyLocal && td.Turno.Hora_Fin > horaActualLocal)))
                .Select(td => new
                {
                    td.Id_Turno,
                    td.Turno!.Fecha,
                    td.Turno.Hora_Inicio,
                    td.Turno.Hora_Fin
                })
                .Distinct()
                .ToListAsync();

            if (turnosFuturos.Count == 0)
                return null;

            var otrasAgendas = await _context.AgendasPeluquero
                .AsNoTracking()
                .Include(a => a.HorariosSemanales)
                .Where(a => a.IdPeluquero == idPeluquero &&
                            a.IdAgenda != idAgendaModificada &&
                            a.Estado == EstadosRegistro.Activo)
                .ToListAsync();

            foreach (var turno in turnosFuturos)
            {
                var diaIso = DiasSemanaIso.DesdeDayOfWeek(turno.Fecha.DayOfWeek);

                var cubiertoEnAgendaEditada =
                    nuevoEstado == EstadosRegistro.Activo &&
                    nuevaDesde <= turno.Fecha &&
                    turno.Fecha <= (nuevaHasta ?? DateOnly.MaxValue) &&
                    nuevosHorarios.Any(h =>
                        h.DiaSemana == diaIso &&
                        h.HoraInicio <= turno.Hora_Inicio &&
                        turno.Hora_Fin <= h.HoraFin);

                if (cubiertoEnAgendaEditada)
                    continue;

                var cubiertoEnOtraAgenda = otrasAgendas.Any(a =>
                    a.FechaDesde <= turno.Fecha &&
                    turno.Fecha <= (a.FechaHasta ?? DateOnly.MaxValue) &&
                    (a.HorariosSemanales ?? Enumerable.Empty<HorarioSemanalDetalle>()).Any(h =>
                        h.DiaSemana == diaIso &&
                        h.HoraInicio <= turno.Hora_Inicio &&
                        turno.Hora_Fin <= h.HoraFin));

                if (!cubiertoEnOtraAgenda)
                {
                    return $"Existen turnos programados (ej. Turno #{turno.Id_Turno} el {turno.Fecha:dd/MM/yyyy} de {turno.Hora_Inicio:HH:mm} a {turno.Hora_Fin:HH:mm}) que quedarían fuera de la agenda o franja horaria modificada. Reasigne o cancele los turnos afectados primero.";
                }
            }

            return null;
        }

        public async Task<ServiceResult<AgendaPeluquero>> ModificarAgendaAsync(AgendaEditarDto dto, int? idUsuarioAdmin = null)
        {
            var agenda = await _context.AgendasPeluquero
                .Include(a => a.HorariosSemanales)
                .Include(a => a.Excepciones)
                .FirstOrDefaultAsync(a => a.IdAgenda == dto.IdAgenda);

            if (agenda == null)
                return ServiceResult<AgendaPeluquero>.Fail("La agenda indicada no existe.");

            if (dto.IdPeluquero > 0 && agenda.IdPeluquero != dto.IdPeluquero)
                return ServiceResult<AgendaPeluquero>.Fail("La agenda indicada no pertenece al peluquero seleccionado.");

            var estadoNorm = NormalizarEstado(dto.Estado);
            if (estadoNorm == null)
                return ServiceResult<AgendaPeluquero>.Fail("El estado indicado para la agenda no es válido.");

            var validVigencia = await ValidarVigenciaAgendaAsync(
                agenda.IdPeluquero,
                dto.FechaDesde,
                dto.FechaHasta,
                estadoNorm,
                agenda.IdAgenda,
                esNuevaAgenda: false,
                fechaDesdeOriginal: agenda.FechaDesde,
                fechaHastaOriginal: agenda.FechaHasta);
            if (!validVigencia.Succeeded)
                return ServiceResult<AgendaPeluquero>.Fail(validVigencia.Message);

            var validHorarios = ValidarSolapamientosHorarios(
                dto.Horarios,
                exigirAlMenosUno: estadoNorm == EstadosRegistro.Activo);
            if (validHorarios.Error != null)
                return ServiceResult<AgendaPeluquero>.Fail(validHorarios.Error.Message);

            // Verificar que las excepciones existentes sigan dentro de la vigencia de la agenda
            var nuevoFin = dto.FechaHasta ?? DateOnly.MaxValue;
            foreach (var ex in agenda.Excepciones ?? Enumerable.Empty<ExcepcionHorario>())
            {
                var localInicio = DateOnly.FromDateTime(ConvertirUtcASalonLocal(ex.FechaDesde));
                var localFin = ObtenerFechaFinEfectivaLocal(ConvertirUtcASalonLocal(ex.FechaHasta));
                if (localInicio < dto.FechaDesde || localFin > nuevoFin)
                {
                    return ServiceResult<AgendaPeluquero>.Fail(
                        $"No se puede acotar la vigencia de la agenda porque la excepción '#{ex.IdExcepcion}: {ex.Motivo}' ({localInicio:dd/MM/yyyy} - {localFin:dd/MM/yyyy}) quedaría fuera del rango.");
                }
            }

            var conflictoTurnos = await ValidarConflictosTurnosFuturosAgendaAsync(
                agenda.IdPeluquero,
                agenda.IdAgenda,
                dto.FechaDesde,
                dto.FechaHasta,
                estadoNorm,
                validHorarios.HorariosValidados);
            if (conflictoTurnos != null)
                return ServiceResult<AgendaPeluquero>.Fail(conflictoTurnos);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                agenda.FechaDesde = dto.FechaDesde;
                agenda.FechaHasta = dto.FechaHasta;
                agenda.Estado = estadoNorm;

                var existentes = (agenda.HorariosSemanales ?? Enumerable.Empty<HorarioSemanalDetalle>()).ToList();
                var idsConservados = new HashSet<int>();

                foreach (var item in validHorarios.HorariosValidados)
                {
                    var match = item.IdHorarioDetalle > 0
                        ? existentes.FirstOrDefault(e => e.IdHorarioDetalle == item.IdHorarioDetalle && !idsConservados.Contains(e.IdHorarioDetalle))
                        : null;

                    if (match != null)
                    {
                        match.DiaSemana = item.DiaSemana;
                        match.TipoTurno = item.TipoTurno;
                        match.HoraInicio = item.HoraInicio;
                        match.HoraFin = item.HoraFin;
                        idsConservados.Add(match.IdHorarioDetalle);
                    }
                    else
                    {
                        _context.HorariosSemanalDetalle.Add(new HorarioSemanalDetalle
                        {
                            IdAgenda = agenda.IdAgenda,
                            DiaSemana = item.DiaSemana,
                            TipoTurno = item.TipoTurno,
                            HoraInicio = item.HoraInicio,
                            HoraFin = item.HoraFin
                        });
                    }
                }

                var aEliminar = existentes.Where(e => !idsConservados.Contains(e.IdHorarioDetalle)).ToList();
                if (aEliminar.Count > 0)
                    _context.HorariosSemanalDetalle.RemoveRange(aEliminar);

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Modificacion",
                    "AgendaPeluquero",
                    ResultadosAuditoria.Exito,
                    $"Modificación de agenda #{agenda.IdAgenda} del peluquero #{agenda.IdPeluquero} (Estado: {agenda.Estado}, Vigencia: {agenda.FechaDesde:yyyy-MM-dd} a {(agenda.FechaHasta?.ToString("yyyy-MM-dd") ?? "Abierta")}, Bloques: {validHorarios.HorariosValidados.Count}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult<AgendaPeluquero>.Ok(agenda, "Agenda laboral actualizada correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<AgendaPeluquero>.Fail("No se pudo actualizar la agenda laboral.");
            }
        }

        public async Task<ServiceResult<AgendaPeluquero>> EliminarAgendaLogicaAsync(
            int idAgenda,
            int idPeluquero = 0,
            int? idUsuarioAdmin = null)
        {
            if (idAgenda <= 0)
                return ServiceResult<AgendaPeluquero>.Fail("Identificador de agenda inválido.");

            var agenda = await _context.AgendasPeluquero
                .Include(a => a.HorariosSemanales)
                .Include(a => a.Excepciones)
                .FirstOrDefaultAsync(a => a.IdAgenda == idAgenda);

            if (agenda == null)
                return ServiceResult<AgendaPeluquero>.Fail("La agenda indicada no existe.");

            if (idPeluquero > 0 && agenda.IdPeluquero != idPeluquero)
                return ServiceResult<AgendaPeluquero>.Fail("La agenda indicada no pertenece al peluquero seleccionado.");

            if (agenda.Estado == EstadosRegistro.Inactivo)
                return ServiceResult<AgendaPeluquero>.Fail("La agenda seleccionada ya se encuentra inactiva.");

            var conflictoTurnos = await ValidarConflictosTurnosFuturosAgendaAsync(
                agenda.IdPeluquero,
                agenda.IdAgenda,
                agenda.FechaDesde,
                agenda.FechaHasta,
                EstadosRegistro.Inactivo,
                Array.Empty<(int, short, string, TimeOnly, TimeOnly)>());

            if (conflictoTurnos != null)
                return ServiceResult<AgendaPeluquero>.Fail(conflictoTurnos);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                agenda.Estado = EstadosRegistro.Inactivo;

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Baja",
                    "AgendaPeluquero",
                    ResultadosAuditoria.Exito,
                    $"Baja lógica de agenda #{agenda.IdAgenda} del peluquero #{agenda.IdPeluquero} (Vigencia: {agenda.FechaDesde:yyyy-MM-dd} a {(agenda.FechaHasta?.ToString("yyyy-MM-dd") ?? "Abierta")}). Horarios ({agenda.HorariosSemanales?.Count ?? 0}) y excepciones ({agenda.Excepciones?.Count ?? 0}) conservados.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult<AgendaPeluquero>.Ok(agenda, "Agenda desactivada correctamente mediante baja lógica.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<AgendaPeluquero>.Fail("No se pudo desactivar la agenda laboral.");
            }
        }

        private async Task<string?> ValidarConflictosTurnosFuturosExcepcionAsync(
            int idPeluquero,
            DateTime desdeUtc,
            DateTime hastaUtc)
        {
            var ahoraLocal = ConvertirUtcASalonLocal(DateTime.UtcNow);
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var horaActualLocal = TimeOnly.FromDateTime(ahoraLocal);
            var localDesdeDate = DateOnly.FromDateTime(ConvertirUtcASalonLocal(desdeUtc));
            var localHastaDate = ObtenerFechaFinEfectivaLocal(ConvertirUtcASalonLocal(hastaUtc));

            var turnosCandidatos = await _context.TurnoDetalles
                .AsNoTracking()
                .Where(td => td.Id_Peluquero == idPeluquero &&
                             td.Turno != null &&
                             (td.Turno.Estado == EstadosTurno.Reservado ||
                              td.Turno.Estado == EstadosTurno.Confirmado ||
                              td.Turno.Estado == EstadosTurno.EnProceso) &&
                             td.Turno.Fecha >= localDesdeDate &&
                             td.Turno.Fecha <= localHastaDate &&
                             (td.Turno.Fecha > hoyLocal ||
                              (td.Turno.Fecha == hoyLocal && td.Turno.Hora_Fin > horaActualLocal)))
                .Select(td => new
                {
                    td.Id_Turno,
                    td.Turno!.Fecha,
                    td.Turno.Hora_Inicio,
                    td.Turno.Hora_Fin
                })
                .Distinct()
                .ToListAsync();

            foreach (var t in turnosCandidatos)
            {
                var inicioTurnoUtc = CombinarSalonLocalAUtc(t.Fecha, t.Hora_Inicio);
                var finTurnoUtc = CombinarSalonLocalAUtc(t.Fecha, t.Hora_Fin);

                if (inicioTurnoUtc < hastaUtc && desdeUtc < finTurnoUtc)
                {
                    return "Existen turnos programados en el rango seleccionado. Por favor, cancele o reasigne los turnos afectados antes de registrar la excepción.";
                }
            }

            return null;
        }

        public async Task<ServiceResult<ExcepcionHorario>> RegistrarExcepcionHorarioAsync(
            ExcepcionCrearDto dto,
            int? idUsuarioAdmin = null)
        {
            var agenda = await _context.AgendasPeluquero
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.IdAgenda == dto.IdAgenda);

            if (agenda == null)
                return ServiceResult<ExcepcionHorario>.Fail("La agenda indicada no existe.");

            if (dto.IdPeluquero > 0 && agenda.IdPeluquero != dto.IdPeluquero)
                return ServiceResult<ExcepcionHorario>.Fail("La agenda indicada no pertenece al peluquero seleccionado.");

            if (agenda.Estado != EstadosRegistro.Activo)
                return ServiceResult<ExcepcionHorario>.Fail("Solo se pueden registrar excepciones sobre una agenda laboral activa.");

            var motivo = NormalizarTexto(dto.Motivo);
            if (string.IsNullOrEmpty(motivo) || dto.FechaDesde == default || dto.FechaHasta == default)
                return ServiceResult<ExcepcionHorario>.Fail("Por favor, complete todos los campos obligatorios de la excepción.");

            if (motivo.Length > 150)
                return ServiceResult<ExcepcionHorario>.Fail("El motivo de la excepción no puede superar los 150 caracteres.");

            var desdeUtc = ConvertirSalonLocalAUtc(dto.FechaDesde);
            var hastaUtc = ConvertirSalonLocalAUtc(dto.FechaHasta);

            if (hastaUtc <= desdeUtc)
                return ServiceResult<ExcepcionHorario>.Fail("El rango ingresado no es válido o se encuentra fuera de la vigencia de la agenda del profesional.");

            var localDesdeDate = DateOnly.FromDateTime(ConvertirUtcASalonLocal(desdeUtc));
            var localHastaDate = ObtenerFechaFinEfectivaLocal(ConvertirUtcASalonLocal(hastaUtc));
            var finAgenda = agenda.FechaHasta ?? DateOnly.MaxValue;
            if (localDesdeDate < agenda.FechaDesde || localHastaDate > finAgenda)
                return ServiceResult<ExcepcionHorario>.Fail("El rango ingresado no es válido o se encuentra fuera de la vigencia de la agenda del profesional.");

            var solapaExcepcion = await _context.ExcepcionesHorario
                .AsNoTracking()
                .AnyAsync(e => e.Agenda != null &&
                               e.Agenda.IdPeluquero == agenda.IdPeluquero &&
                               e.Agenda.Estado == EstadosRegistro.Activo &&
                               e.FechaDesde < hastaUtc &&
                               desdeUtc < e.FechaHasta);

            if (solapaExcepcion)
                return ServiceResult<ExcepcionHorario>.Fail("Ya existe una excepción horaria registrada para este peluquero que se superpone con el rango ingresado.");

            var conflictoTurnos = await ValidarConflictosTurnosFuturosExcepcionAsync(agenda.IdPeluquero, desdeUtc, hastaUtc);
            if (conflictoTurnos != null)
                return ServiceResult<ExcepcionHorario>.Fail(conflictoTurnos);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var excepcion = new ExcepcionHorario
                {
                    IdAgenda = agenda.IdAgenda,
                    FechaDesde = desdeUtc,
                    FechaHasta = hastaUtc,
                    Motivo = motivo
                };

                _context.ExcepcionesHorario.Add(excepcion);
                await _context.SaveChangesAsync();

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Alta",
                    "ExcepcionHorario",
                    ResultadosAuditoria.Exito,
                    $"Alta de excepción horaria #{excepcion.IdExcepcion} en agenda #{agenda.IdAgenda} (peluquero #{agenda.IdPeluquero}, {ConvertirUtcASalonLocal(desdeUtc):yyyy-MM-dd HH:mm} a {ConvertirUtcASalonLocal(hastaUtc):yyyy-MM-dd HH:mm}): {motivo}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult<ExcepcionHorario>.Ok(excepcion, "Excepción horaria registrada correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<ExcepcionHorario>.Fail("No se pudo registrar la excepción horaria.");
            }
        }

        public async Task<ServiceResult<ExcepcionHorario>> ModificarExcepcionHorarioAsync(
            ExcepcionEditarDto dto,
            int? idUsuarioAdmin = null)
        {
            var excepcion = await _context.ExcepcionesHorario
                .Include(e => e.Agenda)
                .FirstOrDefaultAsync(e => e.IdExcepcion == dto.IdExcepcion);

            if (excepcion?.Agenda == null)
                return ServiceResult<ExcepcionHorario>.Fail("La excepción horaria indicada no existe.");

            if (dto.IdPeluquero > 0 && excepcion.Agenda.IdPeluquero != dto.IdPeluquero)
                return ServiceResult<ExcepcionHorario>.Fail("La excepción indicada no pertenece al peluquero seleccionado.");

            if (excepcion.Agenda.Estado != EstadosRegistro.Activo)
                return ServiceResult<ExcepcionHorario>.Fail("Solo se pueden modificar excepciones sobre una agenda laboral activa.");

            var motivo = NormalizarTexto(dto.Motivo);
            if (string.IsNullOrEmpty(motivo) || dto.FechaDesde == default || dto.FechaHasta == default)
                return ServiceResult<ExcepcionHorario>.Fail("Por favor, complete todos los campos obligatorios de la excepción.");

            if (motivo.Length > 150)
                return ServiceResult<ExcepcionHorario>.Fail("El motivo de la excepción no puede superar los 150 caracteres.");

            var desdeUtc = ConvertirSalonLocalAUtc(dto.FechaDesde);
            var hastaUtc = ConvertirSalonLocalAUtc(dto.FechaHasta);

            if (hastaUtc <= desdeUtc)
                return ServiceResult<ExcepcionHorario>.Fail("El rango ingresado no es válido o se encuentra fuera de la vigencia de la agenda del profesional.");

            var agenda = excepcion.Agenda;
            var localDesdeDate = DateOnly.FromDateTime(ConvertirUtcASalonLocal(desdeUtc));
            var localHastaDate = ObtenerFechaFinEfectivaLocal(ConvertirUtcASalonLocal(hastaUtc));
            var finAgenda = agenda.FechaHasta ?? DateOnly.MaxValue;
            if (localDesdeDate < agenda.FechaDesde || localHastaDate > finAgenda)
                return ServiceResult<ExcepcionHorario>.Fail("El rango ingresado no es válido o se encuentra fuera de la vigencia de la agenda del profesional.");

            var solapaOtra = await _context.ExcepcionesHorario
                .AsNoTracking()
                .AnyAsync(e => e.IdExcepcion != excepcion.IdExcepcion &&
                               e.Agenda != null &&
                               e.Agenda.IdPeluquero == agenda.IdPeluquero &&
                               e.Agenda.Estado == EstadosRegistro.Activo &&
                               e.FechaDesde < hastaUtc &&
                               desdeUtc < e.FechaHasta);

            if (solapaOtra)
                return ServiceResult<ExcepcionHorario>.Fail("Ya existe otra excepción horaria registrada para este peluquero que se superpone con el rango ingresado.");

            var conflictoTurnos = await ValidarConflictosTurnosFuturosExcepcionAsync(agenda.IdPeluquero, desdeUtc, hastaUtc);
            if (conflictoTurnos != null)
                return ServiceResult<ExcepcionHorario>.Fail(conflictoTurnos);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                excepcion.FechaDesde = desdeUtc;
                excepcion.FechaHasta = hastaUtc;
                excepcion.Motivo = motivo;

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Modificacion",
                    "ExcepcionHorario",
                    ResultadosAuditoria.Exito,
                    $"Modificación de excepción horaria #{excepcion.IdExcepcion} en agenda #{agenda.IdAgenda} ({ConvertirUtcASalonLocal(desdeUtc):yyyy-MM-dd HH:mm} a {ConvertirUtcASalonLocal(hastaUtc):yyyy-MM-dd HH:mm}): {motivo}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult<ExcepcionHorario>.Ok(excepcion, "Excepción horaria actualizada correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<ExcepcionHorario>.Fail("No se pudo actualizar la excepción horaria.");
            }
        }

        public async Task<ServiceResult> EliminarExcepcionHorarioAsync(
            int idExcepcion,
            int? idUsuarioAdmin = null,
            int idPeluqueroEsperado = 0)
        {
            if (idExcepcion <= 0)
                return ServiceResult.Fail("Identificador de excepción inválido.");

            var excepcion = await _context.ExcepcionesHorario
                .Include(e => e.Agenda)
                .FirstOrDefaultAsync(e => e.IdExcepcion == idExcepcion);
            if (excepcion == null)
                return ServiceResult.Fail("La excepción horaria indicada no existe.");

            if (idPeluqueroEsperado > 0 && excepcion.Agenda?.IdPeluquero != idPeluqueroEsperado)
                return ServiceResult.Fail("La excepción indicada no pertenece al peluquero seleccionado.");

            if (excepcion.Agenda != null && excepcion.Agenda.Estado != EstadosRegistro.Activo)
                return ServiceResult.Fail("Solo se pueden eliminar excepciones sobre una agenda laboral activa.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var idAgenda = excepcion.IdAgenda;
                var idPeluquero = excepcion.Agenda?.IdPeluquero;
                var motivo = excepcion.Motivo;

                _context.ExcepcionesHorario.Remove(excepcion);

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuarioAdmin),
                    "Eliminacion",
                    "ExcepcionHorario",
                    ResultadosAuditoria.Exito,
                    $"Eliminación de excepción horaria #{idExcepcion} (agenda #{idAgenda}, peluquero #{idPeluquero}): {motivo}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("Excepción horaria eliminada correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo eliminar la excepción horaria.");
            }
        }

        public async Task<List<ExcepcionHorarioItemVm>> ObtenerExcepcionesAsync(int idPeluquero, int? idAgenda = null)
        {
            if (idPeluquero <= 0)
                return new List<ExcepcionHorarioItemVm>();

            var query = _context.ExcepcionesHorario
                .AsNoTracking()
                .Where(e => e.Agenda != null && e.Agenda.IdPeluquero == idPeluquero);

            if (idAgenda.HasValue && idAgenda.Value > 0)
                query = query.Where(e => e.IdAgenda == idAgenda.Value);

            var lista = await query.OrderBy(e => e.FechaDesde).ToListAsync();
            return lista.Select(e => new ExcepcionHorarioItemVm
            {
                IdExcepcion = e.IdExcepcion,
                IdAgenda = e.IdAgenda,
                FechaDesdeUtc = e.FechaDesde,
                FechaHastaUtc = e.FechaHasta,
                FechaDesdeLocal = ConvertirUtcASalonLocal(e.FechaDesde),
                FechaHastaLocal = ConvertirUtcASalonLocal(e.FechaHasta),
                Motivo = e.Motivo
            }).ToList();
        }

        // ------------------------------------------------------------------
        // Consultas en solo lectura para futura Gestión de Turnos (Sección 13)
        // ------------------------------------------------------------------
        public async Task<bool> TieneAgendaVigenteConHorariosAsync(int idPeluquero, DateOnly? fechaReferencia = null)
        {
            var fecha = fechaReferencia ?? DateOnly.FromDateTime(ConvertirUtcASalonLocal(DateTime.UtcNow));

            return await _context.AgendasPeluquero
                .AsNoTracking()
                .AnyAsync(a =>
                    a.IdPeluquero == idPeluquero &&
                    a.Estado == EstadosRegistro.Activo &&
                    a.FechaDesde <= fecha &&
                    (a.FechaHasta == null || a.FechaHasta >= fecha) &&
                    a.HorariosSemanales!.Any());
        }

        public Task<ResultadoDisponibilidadAgendaVm> VerificarDisponibilidadAgendaAsync(
            int idPeluquero,
            DateOnly fecha,
            TimeOnly horaInicio,
            TimeOnly horaFin) =>
            VerificarDisponibilidadLaboralAsync(idPeluquero, fecha, horaInicio, horaFin);

        public async Task<ResultadoDisponibilidadAgendaVm> VerificarDisponibilidadLaboralAsync(
            int idPeluquero,
            DateOnly fecha,
            TimeOnly horaInicio,
            TimeOnly horaFin)
        {
            if (horaFin <= horaInicio)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    HoraInicioEvaluada = horaInicio,
                    HoraFinEvaluada = horaFin,
                    MotivoNoDisponible = "La hora de finalización debe ser posterior a la hora de inicio."
                };
            }

            var peluquero = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .FirstOrDefaultAsync(p => p.Id == idPeluquero);

            if (peluquero?.Usuario == null || peluquero.Usuario.Estado != EstadosRegistro.Activo)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    HoraInicioEvaluada = horaInicio,
                    HoraFinEvaluada = horaFin,
                    MotivoNoDisponible = "El peluquero no existe o no se encuentra activo."
                };
            }

            var agendas = await _context.AgendasPeluquero
                .AsNoTracking()
                .Include(a => a.HorariosSemanales)
                .Include(a => a.Excepciones)
                .Where(a => a.IdPeluquero == idPeluquero &&
                            a.Estado == EstadosRegistro.Activo &&
                            a.FechaDesde <= fecha &&
                            (a.FechaHasta == null || a.FechaHasta >= fecha))
                .ToListAsync();

            if (agendas.Count == 0)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    HoraInicioEvaluada = horaInicio,
                    HoraFinEvaluada = horaFin,
                    MotivoNoDisponible = "El peluquero no posee una agenda activa vigente para la fecha solicitada."
                };
            }

            var diaIso = DiasSemanaIso.DesdeDayOfWeek(fecha.DayOfWeek);
            var agendaCompatible = agendas.FirstOrDefault(a =>
                (a.HorariosSemanales ?? Enumerable.Empty<HorarioSemanalDetalle>()).Any(h =>
                    h.DiaSemana == diaIso &&
                    h.HoraInicio <= horaInicio &&
                    horaFin <= h.HoraFin));

            if (agendaCompatible == null)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    HoraInicioEvaluada = horaInicio,
                    HoraFinEvaluada = horaFin,
                    MotivoNoDisponible = $"El peluquero no posee una franja horaria laboral que cubra de {horaInicio:HH:mm} a {horaFin:HH:mm} el día {DiasSemanaIso.Nombre(diaIso)}."
                };
            }

            var inicioUtc = CombinarSalonLocalAUtc(fecha, horaInicio);
            var finUtc = CombinarSalonLocalAUtc(fecha, horaFin);

            var excepcionBloqueante = agendas
                .SelectMany(a => a.Excepciones ?? Enumerable.Empty<ExcepcionHorario>())
                .FirstOrDefault(e => e.FechaDesde < finUtc && inicioUtc < e.FechaHasta);

            if (excepcionBloqueante != null)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = false,
                    IdAgendaAplicable = agendaCompatible.IdAgenda,
                    HoraInicioEvaluada = horaInicio,
                    HoraFinEvaluada = horaFin,
                    MotivoNoDisponible = $"El peluquero registra una excepción horaria en esa franja ({excepcionBloqueante.Motivo})."
                };
            }

            return new ResultadoDisponibilidadAgendaVm
            {
                EstaDisponible = true,
                DisponibleLaboralmente = true,
                IdAgendaAplicable = agendaCompatible.IdAgenda,
                HoraInicioEvaluada = horaInicio,
                HoraFinEvaluada = horaFin
            };
        }

        public async Task<ResultadoDisponibilidadAgendaVm> VerificarDisponibilidadEfectivaAsync(
            int idPeluquero,
            DateOnly fecha,
            TimeOnly horaInicio,
            TimeOnly horaFin,
            int? idTurnoExcluir = null)
        {
            var laboral = await VerificarDisponibilidadLaboralAsync(idPeluquero, fecha, horaInicio, horaFin);
            if (!laboral.DisponibleLaboralmente)
                return laboral;

            var turnoSolapado = await _context.TurnoDetalles
                .AsNoTracking()
                .Where(td => td.Id_Peluquero == idPeluquero &&
                             td.Turno != null &&
                             td.Turno.Fecha == fecha &&
                             (td.Turno.Estado == EstadosTurno.Reservado ||
                              td.Turno.Estado == EstadosTurno.Confirmado ||
                              td.Turno.Estado == EstadosTurno.EnProceso) &&
                             (!idTurnoExcluir.HasValue || td.Id_Turno != idTurnoExcluir.Value) &&
                             td.Turno.Hora_Inicio < horaFin &&
                             horaInicio < td.Turno.Hora_Fin)
                .Select(td => new { td.Id_Turno, td.Turno!.Hora_Inicio, td.Turno.Hora_Fin })
                .FirstOrDefaultAsync();

            if (turnoSolapado != null)
            {
                return new ResultadoDisponibilidadAgendaVm
                {
                    EstaDisponible = false,
                    DisponibleLaboralmente = true,
                    TieneConflictoTurno = true,
                    IdAgendaAplicable = laboral.IdAgendaAplicable,
                    HoraInicioEvaluada = horaInicio,
                    HoraFinEvaluada = horaFin,
                    MotivoNoDisponible = $"El peluquero ya posee un turno superpuesto (#{turnoSolapado.Id_Turno}: {turnoSolapado.Hora_Inicio:HH:mm} - {turnoSolapado.Hora_Fin:HH:mm})."
                };
            }

            return laboral;
        }
    }
}

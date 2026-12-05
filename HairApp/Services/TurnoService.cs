using System.Text.Json;
using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using HairApp.Security;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    /// <summary>
    /// Lógica de negocio integral del Subsistema de Gestión de Turnos:
    /// disponibilidad laboral en 3 niveles, validación de equipamiento simultáneo,
    /// locks transaccionales en PostgreSQL, identificación de clientes presenciales,
    /// promociones, consumo de insumos en finalización, ventas y auditoría.
    /// </summary>
    public class TurnoService
    {
        private readonly ApplicationDbContext _context;
        private readonly AgendaPeluqueroService _agendaService;
        private readonly PeluqueroService _peluqueroService;
        private readonly ClienteService _clienteService;
        private readonly ServicioService _servicioService;
        private readonly PromocionService _promocionService;
        private readonly InventarioService _inventarioService;
        private readonly AuditoriaService _auditoriaService;

        public TurnoService(
            ApplicationDbContext context,
            AgendaPeluqueroService agendaService,
            PeluqueroService peluqueroService,
            ClienteService clienteService,
            ServicioService servicioService,
            PromocionService promocionService,
            InventarioService inventarioService,
            AuditoriaService auditoriaService)
        {
            _context = context;
            _agendaService = agendaService;
            _peluqueroService = peluqueroService;
            _clienteService = clienteService;
            _servicioService = servicioService;
            _promocionService = promocionService;
            _inventarioService = inventarioService;
            _auditoriaService = auditoriaService;
        }

        private static string NormalizarTexto(string? texto) =>
            string.IsNullOrWhiteSpace(texto) ? string.Empty : Regex.Replace(texto.Trim(), @"\s+", " ");

        private static string? TrimOrNull(string? texto) =>
            string.IsNullOrWhiteSpace(texto) ? null : NormalizarTexto(texto);

        private static DateTime AhoraSalonLocal() =>
            AgendaPeluqueroService.ConvertirUtcASalonLocal(DateTime.UtcNow);

        private static DateOnly HoySalonLocal() =>
            DateOnly.FromDateTime(AhoraSalonLocal());

        private Task<ClientePromocion?> BuscarClientePromocionDisponibleAsync(int idPromocion, int idCliente) =>
            _context.ClientePromociones
                .Where(cp => cp.IdPromocion == idPromocion &&
                             cp.IdCliente == idCliente &&
                             cp.IdTurno == null &&
                             cp.Estado == EstadosClientePromocion.Disponible)
                .OrderByDescending(cp => cp.FechaAsignacion)
                .ThenByDescending(cp => cp.IdClientePromocion)
                .FirstOrDefaultAsync();

        // ------------------------------------------------------------------
        // Locks transaccionales deterministas en PostgreSQL
        // ------------------------------------------------------------------
        private static long BuildPeluqueroDiaLockKey(int idPeluquero, DateOnly fecha) =>
            (1L << 56) | ((long)(fecha.DayNumber & 0xFFFFFF) << 32) | (uint)idPeluquero;

        private static long BuildEquipamientoDiaLockKey(int idEquipamiento, DateOnly fecha) =>
            (2L << 56) | ((long)(fecha.DayNumber & 0xFFFFFF) << 32) | (uint)idEquipamiento;

        private static long BuildTurnoLockKey(int idTurno) =>
            (3L << 56) | (uint)idTurno;

        private static long BuildTipoInsumoLockKey(int idTipoInsumo) =>
            (4L << 56) | (uint)idTipoInsumo;

        private async Task AdquirirLocksAdvisoryAsync(IEnumerable<long> keys)
        {
            if (!_context.Database.IsNpgsql())
                return;

            var ordered = keys.Distinct().OrderBy(k => k).ToList();
            foreach (var key in ordered)
            {
                await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})");
            }
        }

        // ------------------------------------------------------------------
        // Contexto de seguridad y permisos del actor autenticado
        // ------------------------------------------------------------------
        public async Task<ActorTurnoContexto?> ObtenerContextoActorAsync(int idUsuario)
        {
            if (idUsuario <= 0)
                return null;

            var usuario = await _context.Usuarios
                .AsNoTracking()
                .Include(u => u.Rol)
                .ThenInclude(r => r!.Rol_permisos!)
                .ThenInclude(rp => rp.Permiso)
                .FirstOrDefaultAsync(u => u.Id == idUsuario);

            if (usuario == null || usuario.Estado != EstadosRegistro.Activo)
                return null;

            var rolNombre = usuario.Rol?.Name;
            var esAdmin = string.Equals(rolNombre, NombresRol.Administrador, StringComparison.OrdinalIgnoreCase);
            var esPeluqueroRol = string.Equals(rolNombre, NombresRol.Peluquero, StringComparison.OrdinalIgnoreCase);
            var tienePermiso = usuario.Rol?.Rol_permisos?.Any(rp =>
                rp.Permiso != null &&
                string.Equals(rp.Permiso.nombre, PoliticasTurnos.PermisoGestionarTurnos, StringComparison.OrdinalIgnoreCase)) == true;

            int? idPeluquero = null;
            if (esPeluqueroRol)
            {
                idPeluquero = await _context.Peluqueros
                    .AsNoTracking()
                    .Where(p => p.IdUsuario == idUsuario)
                    .Select(p => (int?)p.Id)
                    .FirstOrDefaultAsync();

                if (!idPeluquero.HasValue)
                    return null;
            }

            if (!esAdmin && !tienePermiso && !idPeluquero.HasValue)
                return null;

            return new ActorTurnoContexto
            {
                IdUsuario = usuario.Id,
                NombreUsuario = $"{usuario.Nombre} {usuario.Apellido}".Trim(),
                EsAdministrador = esAdmin,
                TienePermisoGlobal = tienePermiso,
                IdPeluqueroPropio = idPeluquero
            };
        }

        private static bool ActorPuedeVerTurno(ActorTurnoContexto actor, IReadOnlyCollection<int> peluquerosTurno)
        {
            if (actor.PuedeGestionarTodos)
                return true;

            return actor.IdPeluqueroPropio.HasValue && peluquerosTurno.Contains(actor.IdPeluqueroPropio.Value);
        }

        private static bool ActorPuedeGestionarTurno(ActorTurnoContexto actor, IReadOnlyCollection<int> peluquerosTurno)
        {
            if (actor.PuedeGestionarTodos)
                return true;

            if (!actor.IdPeluqueroPropio.HasValue || peluquerosTurno.Count == 0)
                return false;

            // Un peluquero sin permiso global solo puede modificar/cancelar/finalizar turnos propios exclusivos
            // (nunca turnos ajenos ni compartidos con otros profesionales).
            return peluquerosTurno.All(idP => idP == actor.IdPeluqueroPropio.Value);
        }

        // ------------------------------------------------------------------
        // Casos de uso integrados de búsqueda
        // ------------------------------------------------------------------
        public async Task<List<ClienteBusquedaItemVm>> BuscarClientesAsync(string? termino, int maxResultados = 20)
        {
            var clientes = await _clienteService.BuscarClientesAsync(termino, maxResultados);
            return clientes
                .Where(c => c.Usuario != null)
                .Select(c => new ClienteBusquedaItemVm
                {
                    IdCliente = c.Id,
                    IdUsuario = c.IdUsuario,
                    Nombre = c.Usuario!.Nombre,
                    Apellido = c.Usuario.Apellido,
                    NombreCompleto = $"{c.Usuario.Nombre} {c.Usuario.Apellido}".Trim(),
                    Dni = c.Usuario.Dni,
                    Telefono = c.Usuario.Telefono,
                    Email = c.Usuario.Email,
                    TieneCuentaWeb = !string.IsNullOrEmpty(c.Usuario.PasswordHash)
                })
                .ToList();
        }

        public async Task<List<ServicioSelectorItemVm>> BuscarServiciosActivosAsync(string? termino = null)
        {
            var query = _context.Servicios
                .AsNoTracking()
                .Where(s => s.Estado == EstadosRegistro.Activo);

            if (!string.IsNullOrWhiteSpace(termino))
            {
                var term = NormalizarTexto(termino).ToLowerInvariant();
                query = query.Where(s =>
                    s.Nombre.ToLower().Contains(term) ||
                    s.Descripcion.ToLower().Contains(term));
            }

            return await query
                .OrderBy(s => s.Nombre)
                .Select(s => new ServicioSelectorItemVm
                {
                    IdServicio = s.Id_servicio,
                    Nombre = s.Nombre,
                    Precio = s.Precio,
                    Duracion = s.Duracion,
                    Descripcion = s.Descripcion
                })
                .ToListAsync();
        }

        public async Task<List<PeluqueroServicioDisponibilidadVm>> BuscarPeluquerosParaServiciosAsync(
            IReadOnlyCollection<int> idsServicios,
            DateOnly fecha,
            TimeOnly? horaInicio = null,
            TimeOnly? horaFin = null,
            int? idTurnoExcluir = null,
            ActorTurnoContexto? actor = null)
        {
            var idsUnicos = idsServicios.Where(id => id > 0).Distinct().ToList();
            if (idsUnicos.Count == 0)
                return new List<PeluqueroServicioDisponibilidadVm>();

            var servicios = await _context.Servicios
                .AsNoTracking()
                .Where(s => idsUnicos.Contains(s.Id_servicio) && s.Estado == EstadosRegistro.Activo)
                .OrderBy(s => s.Nombre)
                .Select(s => new { s.Id_servicio, s.Nombre, s.Duracion })
                .ToListAsync();

            if (servicios.Count == 0)
                return new List<PeluqueroServicioDisponibilidadVm>();

            var fechaEval = fecha == default ? HoySalonLocal() : fecha;
            TimeOnly? finEfectivo = horaFin;
            if (horaInicio.HasValue && !finEfectivo.HasValue)
            {
                var durTotal = servicios.Sum(s => s.Duracion);
                var finTs = horaInicio.Value.ToTimeSpan().Add(TimeSpan.FromMinutes(durTotal));
                if (finTs < TimeSpan.FromDays(1))
                    finEfectivo = TimeOnly.FromTimeSpan(finTs);
            }

            var resultado = new List<PeluqueroServicioDisponibilidadVm>();

            foreach (var srv in servicios)
            {
                var habilitados = await _peluqueroService.ObtenerPeluquerosPorServicioAsync(
                    srv.Id_servicio,
                    soloConAgendaVigente: false,
                    fechaReferencia: fechaEval);

                if (actor != null && !actor.PuedeGestionarTodos && actor.IdPeluqueroPropio.HasValue)
                {
                    habilitados = habilitados
                        .Where(p => p.IdPeluquero == actor.IdPeluqueroPropio.Value)
                        .ToList();
                }

                var itemsPeluquero = new List<PeluqueroConDisponibilidadVm>();
                foreach (var p in habilitados)
                {
                    var disponible = p.TieneAgendaVigente;
                    string? motivo = p.TieneAgendaVigente ? null : "Sin agenda laboral vigente en esa fecha.";

                    if (horaInicio.HasValue && finEfectivo.HasValue && finEfectivo.Value > horaInicio.Value)
                    {
                        var disp = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                            p.IdPeluquero,
                            fechaEval,
                            horaInicio.Value,
                            finEfectivo.Value,
                            idTurnoExcluir);
                        disponible = disp.EstaDisponible;
                        motivo = disp.MotivoNoDisponible;
                    }
                    else if (horaInicio.HasValue)
                    {
                        var disp = await _peluqueroService.VerificarDisponibilidadParaServicioAsync(
                            p.IdPeluquero,
                            srv.Id_servicio,
                            fechaEval,
                            horaInicio.Value,
                            idTurnoExcluir);
                        disponible = disp.EstaDisponible;
                        motivo = disp.MotivoNoDisponible;
                    }

                    itemsPeluquero.Add(new PeluqueroConDisponibilidadVm
                    {
                        IdPeluquero = p.IdPeluquero,
                        IdUsuario = p.IdUsuario,
                        NombreCompleto = p.NombreCompleto,
                        FotoPerfil = p.FotoPerfil,
                        TieneAgendaVigente = p.TieneAgendaVigente,
                        DisponibleEnHorario = disponible,
                        MotivoNoDisponible = motivo
                    });
                }

                resultado.Add(new PeluqueroServicioDisponibilidadVm
                {
                    IdServicio = srv.Id_servicio,
                    NombreServicio = srv.Nombre,
                    Peluqueros = itemsPeluquero
                });
            }

            return resultado;
        }

        // ------------------------------------------------------------------
        // Equipamiento simultáneo y recetas de insumos
        // ------------------------------------------------------------------
        private async Task<Dictionary<int, int>> CalcularRequerimientosEquipamientoTurnoAsync(
            IReadOnlyCollection<AsignacionServicioPeluqueroDto> asignaciones)
        {
            var idsServicios = asignaciones.Select(a => a.IdServicio).Where(id => id > 0).Distinct().ToList();
            if (idsServicios.Count == 0)
                return new Dictionary<int, int>();

            var relaciones = await _context.ServicioEquipamientos
                .AsNoTracking()
                .Where(se => idsServicios.Contains(se.IdServicio))
                .ToListAsync();

            if (relaciones.Count == 0)
                return new Dictionary<int, int>();

            var relPorServicio = relaciones
                .GroupBy(se => se.IdServicio)
                .ToDictionary(g => g.Key, g => g.ToList());

            // Para un mismo peluquero en el mismo turno (cliente único), los servicios se realizan
            // secuencialmente: requiere el máximo por equipamiento entre sus servicios.
            // Si hay varios peluqueros trabajando en paralelo en el turno, sus necesidades simultáneas se suman.
            var acumulado = new Dictionary<int, int>();
            foreach (var grupoPeluquero in asignaciones.GroupBy(a => a.IdPeluquero))
            {
                var maxPorPeluquero = new Dictionary<int, int>();
                foreach (var asig in grupoPeluquero)
                {
                    if (!relPorServicio.TryGetValue(asig.IdServicio, out var eqs))
                        continue;

                    foreach (var se in eqs)
                    {
                        if (!maxPorPeluquero.TryGetValue(se.IdEquipamiento, out var prev) || se.CantidadRequerida > prev)
                            maxPorPeluquero[se.IdEquipamiento] = se.CantidadRequerida;
                    }
                }

                foreach (var kv in maxPorPeluquero)
                {
                    acumulado[kv.Key] = acumulado.GetValueOrDefault(kv.Key) + kv.Value;
                }
            }

            return acumulado;
        }

        public async Task<(bool Valido, List<string> Conflictos, List<TurnoEquipamientoRequeridoVm> Detalle)>
            ValidarDisponibilidadEquipamientoAsync(
                DateOnly fecha,
                TimeOnly horaInicio,
                TimeOnly horaFin,
                IReadOnlyCollection<AsignacionServicioPeluqueroDto> asignaciones,
                int? idTurnoExcluir = null)
        {
            var reqs = await CalcularRequerimientosEquipamientoTurnoAsync(asignaciones);
            if (reqs.Count == 0)
                return (true, new List<string>(), new List<TurnoEquipamientoRequeridoVm>());

            var idsEq = reqs.Keys.ToList();
            var equipamientosDb = await _context.Equipamientos
                .AsNoTracking()
                .Where(e => idsEq.Contains(e.IdEquipamiento))
                .ToDictionaryAsync(e => e.IdEquipamiento);

            var conflictos = new List<string>();
            var detalleVm = new List<TurnoEquipamientoRequeridoVm>();

            var otrosTurnosActivos = await _context.Turnos
                .AsNoTracking()
                .Where(t => t.Fecha == fecha &&
                            (t.Estado == EstadosTurno.Reservado ||
                             t.Estado == EstadosTurno.Confirmado ||
                             t.Estado == EstadosTurno.EnProceso) &&
                            (!idTurnoExcluir.HasValue || t.Id_Turno != idTurnoExcluir.Value) &&
                            t.Hora_Inicio < horaFin &&
                            horaInicio < t.Hora_Fin)
                .Select(t => new
                {
                    t.Id_Turno,
                    t.Hora_Inicio,
                    t.Hora_Fin,
                    Detalles = t.Detalles!.Select(td => new AsignacionServicioPeluqueroDto
                    {
                        IdServicio = td.Id_Servicio,
                        IdPeluquero = td.Id_Peluquero
                    }).ToList()
                })
                .ToListAsync();

            var ocupacionesOtros = new List<(TimeOnly Inicio, TimeOnly Fin, Dictionary<int, int> Reqs)>();
            foreach (var otro in otrosTurnosActivos)
            {
                var reqOtro = await CalcularRequerimientosEquipamientoTurnoAsync(otro.Detalles);
                if (reqOtro.Count > 0)
                    ocupacionesOtros.Add((otro.Hora_Inicio, otro.Hora_Fin, reqOtro));
            }

            foreach (var kv in reqs)
            {
                if (!equipamientosDb.TryGetValue(kv.Key, out var eq))
                {
                    conflictos.Add($"El equipamiento requerido #{kv.Key} no existe.");
                    continue;
                }

                detalleVm.Add(new TurnoEquipamientoRequeridoVm
                {
                    IdEquipamiento = eq.IdEquipamiento,
                    Nombre = eq.Nombre,
                    Marca = eq.Marca,
                    NroSerie = eq.NroSerie,
                    CantidadRequerida = kv.Value,
                    CantidadTotalInventario = eq.Cantidad
                });

                if (eq.Estado != EstadosEquipamiento.Activo || eq.Cantidad <= 0)
                {
                    conflictos.Add($"El equipamiento '{eq.Nombre}' no está disponible actualmente (estado: {eq.Estado}).");
                    continue;
                }

                if (kv.Value > eq.Cantidad)
                {
                    conflictos.Add(
                        $"El equipamiento '{eq.Nombre}' requiere {kv.Value} unidad(es), pero el inventario total dispone de {eq.Cantidad}.");
                    continue;
                }

                // Sweep-line semiabierto en [horaInicio, horaFin)
                var baseOcupado = 0;
                var eventos = new List<(TimeOnly Instante, int Delta)>();

                foreach (var (iniO, finO, reqO) in ocupacionesOtros)
                {
                    if (!reqO.TryGetValue(kv.Key, out var qtyO) || qtyO <= 0)
                        continue;

                    if (iniO <= horaInicio && finO > horaInicio)
                        baseOcupado += qtyO;
                    else if (iniO > horaInicio && iniO < horaFin)
                        eventos.Add((iniO, qtyO));

                    if (finO > horaInicio && finO < horaFin)
                        eventos.Add((finO, -qtyO));
                }

                var maxSimultaneo = baseOcupado;
                var actual = baseOcupado;
                foreach (var ev in eventos.OrderBy(e => e.Instante).ThenBy(e => e.Delta))
                {
                    actual += ev.Delta;
                    if (actual > maxSimultaneo)
                        maxSimultaneo = actual;
                }

                if (maxSimultaneo + kv.Value > eq.Cantidad)
                {
                    conflictos.Add(
                        $"Conflicto de equipamiento '{eq.Nombre}' entre {horaInicio:HH:mm} y {horaFin:HH:mm}: en uso simultáneo {maxSimultaneo}/{eq.Cantidad}, requerido adicional {kv.Value}.");
                }
            }

            return (conflictos.Count == 0, conflictos, detalleVm);
        }

        private async Task<(List<TurnoInsumoRequeridoVm> Insumos, List<string> Conflictos, List<string> Advertencias)> ObtenerInsumosRequeridosParaServiciosAsync(
            IReadOnlyCollection<int> idsServicios,
            DateOnly fechaReferencia)
        {
            var idsUnicos = idsServicios.Where(id => id > 0).Distinct().ToList();
            if (idsUnicos.Count == 0)
                return (new List<TurnoInsumoRequeridoVm>(), new List<string>(), new List<string>());

            var recetas = await _context.ServicioInsumo
                .AsNoTracking()
                .Include(si => si.TipoInsumo)
                .Where(si => idsUnicos.Contains(si.Id_Servicio))
                .ToListAsync();

            if (recetas.Count == 0)
                return (new List<TurnoInsumoRequeridoVm>(), new List<string>(), new List<string>());

            var agrupados = recetas
                .GroupBy(si => si.Id_TipoInsumo)
                .Select(g => new
                {
                    IdTipoInsumo = g.Key,
                    Tipo = g.First().TipoInsumo,
                    CantidadRequerida = g.Sum(x => x.Cantidad_Estimada)
                })
                .OrderBy(x => x.Tipo?.Nombre ?? string.Empty)
                .ToList();

            var detalleStock = await _inventarioService.ObtenerDetalleStockPorTiposAsync(
                agrupados.Select(x => x.IdTipoInsumo).ToList(),
                fechaReferencia);

            var items = new List<TurnoInsumoRequeridoVm>();
            var conflictos = new List<string>();
            var advertencias = new List<string>();

            foreach (var g in agrupados)
            {
                detalleStock.TryGetValue(g.IdTipoInsumo, out var st);
                var stock = st?.StockVigente ?? 0m;
                var stockVencido = st?.StockVencido ?? 0m;
                var sinReceta = g.CantidadRequerida <= 0m;
                var tipoActivo = (g.Tipo?.EstadoTipoInsumo ?? st?.EstadoTipoInsumo ?? EstadosRegistro.Activo) == EstadosRegistro.Activo;
                var suficiente = sinReceta || (tipoActivo && stock >= g.CantidadRequerida);
                var nombre = g.Tipo?.Nombre ?? st?.Nombre ?? $"Insumo #{g.IdTipoInsumo}";
                var unidad = g.Tipo?.UnidadMedida ?? st?.UnidadMedida ?? string.Empty;

                items.Add(new TurnoInsumoRequeridoVm
                {
                    IdTipoInsumo = g.IdTipoInsumo,
                    NombreTipoInsumo = nombre,
                    Marca = g.Tipo?.Marca ?? st?.Marca,
                    UnidadMedida = unidad,
                    CantidadRequerida = g.CantidadRequerida,
                    StockDisponible = stock,
                    StockVencido = stockVencido,
                    StockSuficiente = suficiente,
                    SinRecetaDefinida = sinReceta
                });

                if (sinReceta)
                {
                    advertencias.Add($"El insumo '{nombre}' está asociado sin cantidad estimada (> 0); al finalizar no se realizará descuento ficticio.");
                }
                else if (!tipoActivo)
                {
                    var msg = $"El insumo requerido '{nombre}' se encuentra inactivo.";
                    conflictos.Add(msg);
                    advertencias.Add(msg);
                }
                else if (!suficiente)
                {
                    string msg;
                    if (stock <= 0m && stockVencido > 0m)
                    {
                        msg = $"Los insumos requeridos están vencidos ({nombre}: {stockVencido:0.###} {unidad} vencidos excluidos).";
                    }
                    else if (stockVencido > 0m)
                    {
                        msg = $"No hay stock vigente suficiente de {nombre} (vigente: {stock:0.###} {unidad}, vencidos excluidos: {stockVencido:0.###} {unidad}; requerido: {g.CantidadRequerida:0.###} {unidad}).";
                    }
                    else
                    {
                        msg = $"No hay stock suficiente de {nombre} (disponible: {stock:0.###} {unidad}; requerido: {g.CantidadRequerida:0.###} {unidad}).";
                    }
                    conflictos.Add(msg);
                    advertencias.Add(msg);
                }
            }

            return (items, conflictos, advertencias);
        }

        /// <summary>
        /// Evalúa en solo lectura la disponibilidad integral de todos los servicios activos del catálogo:
        /// insumos vigentes (considerando consumo acumulado de servicios ya seleccionados),
        /// peluqueros habilitados y disponibilidad en la franja horaria, y equipamiento requerido.
        /// Nunca modifica el inventario ni la base de datos.
        /// </summary>
        public async Task<CatalogoServiciosDisponibilidadVm> ConsultarDisponibilidadServiciosAsync(
            ServicioDisponibilidadRequestDto dto,
            ActorTurnoContexto? actor = null)
        {
            var hoyLocal = HoySalonLocal();
            var fechaEval = dto.Fecha.HasValue && dto.Fecha.Value != default ? dto.Fecha.Value : hoyLocal;
            var esFutura = fechaEval > hoyLocal;

            var seleccionados = (dto.AsignacionesSeleccionadas ?? new List<AsignacionServicioPeluqueroDto>())
                .Where(a => a.IdServicio > 0)
                .GroupBy(a => a.IdServicio)
                .Select(g => g.First())
                .ToList();
            var mapaSeleccionados = seleccionados.ToDictionary(a => a.IdServicio, a => a.IdPeluquero);

            var serviciosDb = await _context.Servicios
                .AsNoTracking()
                .Where(s => s.Estado == EstadosRegistro.Activo)
                .OrderBy(s => s.Nombre)
                .ToListAsync();

            if (serviciosDb.Count == 0)
            {
                return new CatalogoServiciosDisponibilidadVm
                {
                    FechaEvaluada = fechaEval,
                    HoraInicioEvaluada = dto.HoraInicio,
                    HorarioEvaluado = dto.HoraInicio.HasValue,
                    EsReservaFutura = esFutura
                };
            }

            var idsServicios = serviciosDb.Select(s => s.Id_servicio).ToList();
            var duracionSeleccionados = serviciosDb
                .Where(s => mapaSeleccionados.ContainsKey(s.Id_servicio))
                .Sum(s => s.Duracion);

            // Cargar recetas de insumos en lote
            var recetas = await _context.ServicioInsumo
                .AsNoTracking()
                .Include(si => si.TipoInsumo)
                .Where(si => idsServicios.Contains(si.Id_Servicio))
                .ToListAsync();

            var recetasPorServicio = recetas
                .GroupBy(si => si.Id_Servicio)
                .ToDictionary(g => g.Key, g => g.ToList());

            var idsTipos = recetas.Select(r => r.Id_TipoInsumo).Distinct().ToList();
            var stockPorTipo = await _inventarioService.ObtenerDetalleStockPorTiposAsync(idsTipos, fechaEval);

            var consumoSeleccionadoPorTipo = new Dictionary<int, decimal>();
            foreach (var r in recetas.Where(r => mapaSeleccionados.ContainsKey(r.Id_Servicio) && r.Cantidad_Estimada > 0m))
            {
                consumoSeleccionadoPorTipo[r.Id_TipoInsumo] =
                    consumoSeleccionadoPorTipo.GetValueOrDefault(r.Id_TipoInsumo, 0m) + r.Cantidad_Estimada;
            }

            // Cargar equipamiento por servicio en lote
            var relacionesEq = await _context.ServicioEquipamientos
                .AsNoTracking()
                .Include(se => se.Equipamiento)
                .Where(se => idsServicios.Contains(se.IdServicio))
                .ToListAsync();

            var eqPorServicio = relacionesEq
                .GroupBy(se => se.IdServicio)
                .ToDictionary(g => g.Key, g => g.ToList());

            // Cargar peluqueros habilitados activos en lote
            var peluquerosQuery = _context.PeluqueroServicios
                .AsNoTracking()
                .Where(ps => idsServicios.Contains(ps.ServicioId) &&
                             ps.Peluquero != null &&
                             ps.Peluquero.Usuario != null &&
                             ps.Peluquero.Usuario.Estado == EstadosRegistro.Activo);

            if (actor != null && !actor.PuedeGestionarTodos && actor.IdPeluqueroPropio.HasValue)
            {
                var idPelPropio = actor.IdPeluqueroPropio.Value;
                peluquerosQuery = peluquerosQuery.Where(ps => ps.PeluqueroId == idPelPropio);
            }

            var habRows = await peluquerosQuery
                .Select(ps => new
                {
                    ps.ServicioId,
                    IdPeluquero = ps.Peluquero!.Id,
                    IdUsuario = ps.Peluquero.IdUsuario,
                    NombreCompleto = ps.Peluquero.Usuario!.Nombre + " " + ps.Peluquero.Usuario.Apellido,
                    ps.Peluquero.Usuario.FotoPerfil,
                    TieneAgendaVigente = ps.Peluquero.Agendas!.Any(a =>
                        a.Estado == EstadosRegistro.Activo &&
                        a.FechaDesde <= fechaEval &&
                        (a.FechaHasta == null || a.FechaHasta >= fechaEval) &&
                        a.HorariosSemanales!.Any())
                })
                .OrderBy(x => x.NombreCompleto)
                .ToListAsync();

            var habPorServicio = habRows
                .GroupBy(x => x.ServicioId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var dispCache = new Dictionary<(int IdPel, TimeOnly Ini, TimeOnly Fin), ResultadoDisponibilidadAgendaVm>();
            async Task<ResultadoDisponibilidadAgendaVm> EvaluarAgendaCachedAsync(int idPel, TimeOnly ini, TimeOnly fin)
            {
                var key = (idPel, ini, fin);
                if (!dispCache.TryGetValue(key, out var cached))
                {
                    cached = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                        idPel,
                        fechaEval,
                        ini,
                        fin,
                        dto.IdTurnoExcluir);
                    dispCache[key] = cached;
                }
                return cached;
            }

            TimeOnly? horaFinResumen = null;
            if (dto.HoraInicio.HasValue && duracionSeleccionados > 0)
            {
                var tsFin = dto.HoraInicio.Value.ToTimeSpan().Add(TimeSpan.FromMinutes(duracionSeleccionados));
                if (tsFin < TimeSpan.FromDays(1))
                    horaFinResumen = dto.HoraFinManual ?? TimeOnly.FromTimeSpan(tsFin);
            }
            else if (dto.HoraInicio.HasValue && dto.HoraFinManual.HasValue)
            {
                horaFinResumen = dto.HoraFinManual;
            }

            var itemsVm = new List<ServicioDisponibilidadItemVm>(serviciosDb.Count);
            foreach (var srv in serviciosDb)
            {
                var yaSeleccionado = mapaSeleccionados.TryGetValue(srv.Id_servicio, out var idPelAsignado);
                var motivos = new List<string>();

                // 1. Disponibilidad de insumos (escenarios A-E, excluyendo vencidos y considerando consumo acumulado)
                var recetasSrv = recetasPorServicio.GetValueOrDefault(srv.Id_servicio) ?? new();
                var requiereInsumos = recetasSrv.Count > 0;
                var insumosOk = true;
                var tieneVencidosRelevantes = false;

                foreach (var r in recetasSrv.Where(x => x.Cantidad_Estimada > 0m))
                {
                    stockPorTipo.TryGetValue(r.Id_TipoInsumo, out var st);
                    var stockVig = st?.StockVigente ?? 0m;
                    var stockVen = st?.StockVencido ?? 0m;
                    var nombreIns = r.TipoInsumo?.Nombre ?? st?.Nombre ?? $"insumo #{r.Id_TipoInsumo}";
                    var unidad = r.TipoInsumo?.UnidadMedida ?? st?.UnidadMedida ?? string.Empty;
                    var tipoActivo = (r.TipoInsumo?.EstadoTipoInsumo ?? st?.EstadoTipoInsumo ?? EstadosRegistro.Activo) == EstadosRegistro.Activo;

                    if (stockVen > 0m)
                        tieneVencidosRelevantes = true;

                    var consumoBase = consumoSeleccionadoPorTipo.GetValueOrDefault(r.Id_TipoInsumo, 0m);
                    var requeridoTotal = yaSeleccionado ? consumoBase : consumoBase + r.Cantidad_Estimada;

                    if (!tipoActivo)
                    {
                        insumosOk = false;
                        motivos.Add($"el insumo '{nombreIns}' se encuentra inactivo");
                    }
                    else if (stockVig < requeridoTotal)
                    {
                        insumosOk = false;
                        if (stockVig <= 0m && stockVen > 0m)
                        {
                            motivos.Add($"los insumos requeridos están vencidos ({nombreIns})");
                        }
                        else if (stockVen > 0m)
                        {
                            motivos.Add($"no hay stock vigente suficiente de {nombreIns} (vigente: {stockVig:0.###} {unidad}, vencidos excluidos: {stockVen:0.###} {unidad}; requerido: {requeridoTotal:0.###} {unidad})");
                        }
                        else
                        {
                            motivos.Add($"no hay stock suficiente de {nombreIns} (disponible: {stockVig:0.###} {unidad}; requerido: {requeridoTotal:0.###} {unidad})");
                        }
                    }
                }

                // 2. Peluqueros habilitados y disponibilidad horaria
                var habs = habPorServicio.GetValueOrDefault(srv.Id_servicio) ?? new();
                var pelHabilitadosOk = habs.Count > 0;
                bool? horarioPeluqueroOk = null;
                var peluquerosVm = new List<PeluqueroConDisponibilidadVm>(habs.Count);

                TimeOnly? finVentanaSrv = null;
                var ventanaValida = false;
                var excedeCierreDia = false;

                if (dto.HoraInicio.HasValue)
                {
                    if (dto.HoraFinManual.HasValue && dto.HoraFinManual.Value > dto.HoraInicio.Value)
                    {
                        finVentanaSrv = dto.HoraFinManual.Value;
                        ventanaValida = true;
                    }
                    else
                    {
                        var durVentana = yaSeleccionado
                            ? Math.Max(srv.Duracion, duracionSeleccionados)
                            : duracionSeleccionados + srv.Duracion;
                        var tsFin = dto.HoraInicio.Value.ToTimeSpan().Add(TimeSpan.FromMinutes(durVentana));
                        if (tsFin >= TimeSpan.FromDays(1))
                        {
                            excedeCierreDia = true;
                        }
                        else
                        {
                            finVentanaSrv = TimeOnly.FromTimeSpan(tsFin);
                            ventanaValida = finVentanaSrv.Value > dto.HoraInicio.Value;
                        }
                    }
                }

                if (!pelHabilitadosOk)
                {
                    motivos.Add("no tiene peluqueros habilitados");
                }
                else
                {
                    foreach (var p in habs)
                    {
                        bool dispPel = p.TieneAgendaVigente;
                        string? motivoPel = p.TieneAgendaVigente ? null : "Sin agenda laboral vigente en la fecha.";

                        if (dto.HoraInicio.HasValue)
                        {
                            if (excedeCierreDia || !ventanaValida || !finVentanaSrv.HasValue)
                            {
                                dispPel = false;
                                motivoPel = $"La duración supera las 23:59 del día desde las {dto.HoraInicio.Value:HH:mm}.";
                            }
                            else
                            {
                                var eval = await EvaluarAgendaCachedAsync(p.IdPeluquero, dto.HoraInicio.Value, finVentanaSrv.Value);
                                dispPel = eval.EstaDisponible;
                                motivoPel = eval.MotivoNoDisponible;
                            }
                        }

                        peluquerosVm.Add(new PeluqueroConDisponibilidadVm
                        {
                            IdPeluquero = p.IdPeluquero,
                            IdUsuario = p.IdUsuario,
                            NombreCompleto = p.NombreCompleto.Trim(),
                            FotoPerfil = p.FotoPerfil,
                            TieneAgendaVigente = p.TieneAgendaVigente,
                            DisponibleEnHorario = dispPel,
                            MotivoNoDisponible = motivoPel
                        });
                    }

                    if (dto.HoraInicio.HasValue)
                    {
                        if (excedeCierreDia)
                        {
                            horarioPeluqueroOk = false;
                            motivos.Add($"la duración supera el cierre del día desde las {dto.HoraInicio.Value:HH:mm}");
                        }
                        else if (peluquerosVm.All(p => !p.DisponibleEnHorario))
                        {
                            horarioPeluqueroOk = false;
                            motivos.Add("no hay peluqueros disponibles en el horario seleccionado");
                        }
                        else if (yaSeleccionado && idPelAsignado > 0)
                        {
                            var elegido = peluquerosVm.FirstOrDefault(p => p.IdPeluquero == idPelAsignado);
                            if (elegido == null || !elegido.DisponibleEnHorario)
                            {
                                horarioPeluqueroOk = false;
                                motivos.Add(elegido?.MotivoNoDisponible ?? "el peluquero asignado no está disponible en el horario seleccionado");
                            }
                            else
                            {
                                horarioPeluqueroOk = true;
                            }
                        }
                        else
                        {
                            horarioPeluqueroOk = true;
                        }
                    }
                }

                // 3. Equipamiento estático y simultáneo
                var eqOk = true;
                var eqsSrv = eqPorServicio.GetValueOrDefault(srv.Id_servicio) ?? new();
                if (eqsSrv.Count > 0)
                {
                    foreach (var se in eqsSrv)
                    {
                        if (se.Equipamiento == null || se.Equipamiento.Estado != EstadosEquipamiento.Activo || se.Equipamiento.Cantidad < se.CantidadRequerida)
                        {
                            eqOk = false;
                            motivos.Add("no hay equipamiento disponible para realizarlo");
                            break;
                        }
                    }

                    if (eqOk && dto.HoraInicio.HasValue && ventanaValida && finVentanaSrv.HasValue && peluquerosVm.Count > 0)
                    {
                        var pelCandidato = yaSeleccionado && idPelAsignado > 0
                            ? idPelAsignado
                            : (peluquerosVm.FirstOrDefault(p => p.DisponibleEnHorario)?.IdPeluquero ?? peluquerosVm[0].IdPeluquero);

                        var candAsignaciones = seleccionados
                            .Where(a => a.IdServicio != srv.Id_servicio && a.IdPeluquero > 0)
                            .ToList();
                        if (pelCandidato > 0)
                        {
                            candAsignaciones.Add(new AsignacionServicioPeluqueroDto
                            {
                                IdServicio = srv.Id_servicio,
                                IdPeluquero = pelCandidato
                            });
                        }

                        var (eqVentanaOk, eqConflictos, _) = await ValidarDisponibilidadEquipamientoAsync(
                            fechaEval,
                            dto.HoraInicio.Value,
                            finVentanaSrv.Value,
                            candAsignaciones,
                            dto.IdTurnoExcluir);

                        if (!eqVentanaOk)
                        {
                            eqOk = false;
                            motivos.Add($"no hay equipamiento disponible para realizarlo ({string.Join("; ", eqConflictos)})");
                        }
                    }
                }

                var motivosDist = motivos.Where(m => !string.IsNullOrWhiteSpace(m)).Distinct().ToList();
                string estadoDisp;
                string etiquetaDisp;
                string msgIndisp = string.Empty;

                if (motivosDist.Count > 0)
                {
                    estadoDisp = EstadosDisponibilidadServicio.NoDisponible;
                    etiquetaDisp = "No disponible";
                    msgIndisp = $"El servicio no está disponible: {string.Join("; ", motivosDist)}.";
                }
                else if (!dto.HoraInicio.HasValue)
                {
                    estadoDisp = EstadosDisponibilidadServicio.ConsultarHorario;
                    etiquetaDisp = "Consultar horario";
                }
                else
                {
                    estadoDisp = EstadosDisponibilidadServicio.Disponible;
                    etiquetaDisp = "Disponible";
                }

                itemsVm.Add(new ServicioDisponibilidadItemVm
                {
                    IdServicio = srv.Id_servicio,
                    Nombre = srv.Nombre,
                    Precio = srv.Precio,
                    Duracion = srv.Duracion,
                    Descripcion = srv.Descripcion,
                    EstadoDisponibilidad = estadoDisp,
                    EtiquetaDisponibilidad = etiquetaDisp,
                    MotivosIndisponibilidad = motivosDist,
                    MensajeIndisponibilidad = msgIndisp,
                    InsumosOk = insumosOk,
                    PeluquerosHabilitadosOk = pelHabilitadosOk,
                    HorarioPeluqueroOk = horarioPeluqueroOk,
                    EquipamientoOk = eqOk,
                    CantidadPeluquerosHabilitados = peluquerosVm.Count,
                    CantidadPeluquerosDisponibles = peluquerosVm.Count(p => p.DisponibleEnHorario),
                    Peluqueros = peluquerosVm,
                    RequiereInsumos = requiereInsumos,
                    TieneLotesVencidosRelevantes = tieneVencidosRelevantes,
                    EsEstimacionFuturaInsumos = requiereInsumos && esFutura
                });
            }

            return new CatalogoServiciosDisponibilidadVm
            {
                FechaEvaluada = fechaEval,
                HoraInicioEvaluada = dto.HoraInicio,
                HoraFinEvaluada = horaFinResumen,
                HorarioEvaluado = dto.HoraInicio.HasValue,
                EsReservaFutura = esFutura,
                Servicios = itemsVm
            };
        }

        // ------------------------------------------------------------------
        // Horarios disponibles y simulación previa
        // ------------------------------------------------------------------
        public async Task<List<HorarioDisponibleSlotVm>> ObtenerHorariosDisponiblesAsync(
            DateOnly fecha,
            IReadOnlyCollection<AsignacionServicioPeluqueroDto> asignaciones,
            int? idTurnoExcluir = null,
            bool esEspontaneo = false,
            int pasoMinutos = 15)
        {
            if (fecha == default || asignaciones == null || asignaciones.Count == 0 || pasoMinutos <= 0)
                return new List<HorarioDisponibleSlotVm>();

            var validAsig = asignaciones
                .Where(a => a.IdServicio > 0 && a.IdPeluquero > 0)
                .ToList();

            if (validAsig.Count != asignaciones.Count || validAsig.Select(a => a.IdServicio).Distinct().Count() != validAsig.Count)
                return new List<HorarioDisponibleSlotVm>();

            var idsServicios = validAsig.Select(a => a.IdServicio).Distinct().ToList();
            var servicios = await _context.Servicios
                .AsNoTracking()
                .Where(s => idsServicios.Contains(s.Id_servicio) && s.Estado == EstadosRegistro.Activo)
                .ToListAsync();

            if (servicios.Count != idsServicios.Count)
                return new List<HorarioDisponibleSlotVm>();

            var duracionTotal = servicios.Sum(s => s.Duracion);
            if (duracionTotal <= 0)
                return new List<HorarioDisponibleSlotVm>();

            var idsPeluqueros = validAsig.Select(a => a.IdPeluquero).Distinct().ToList();
            var habilitaciones = await _context.PeluqueroServicios
                .AsNoTracking()
                .Where(ps => idsServicios.Contains(ps.ServicioId) && idsPeluqueros.Contains(ps.PeluqueroId))
                .Select(ps => new { ps.PeluqueroId, ps.ServicioId })
                .ToListAsync();

            foreach (var asig in validAsig)
            {
                if (!habilitaciones.Any(h => h.PeluqueroId == asig.IdPeluquero && h.ServicioId == asig.IdServicio))
                    return new List<HorarioDisponibleSlotVm>();
            }

            var agendas = await _context.AgendasPeluquero
                .AsNoTracking()
                .Include(a => a.HorariosSemanales)
                .Where(a => idsPeluqueros.Contains(a.IdPeluquero) &&
                            a.Estado == EstadosRegistro.Activo &&
                            a.FechaDesde <= fecha &&
                            (a.FechaHasta == null || a.FechaHasta >= fecha))
                .ToListAsync();

            var diaIso = DiasSemanaIso.DesdeDayOfWeek(fecha.DayOfWeek);
            var bloques = agendas
                .SelectMany(a => a.HorariosSemanales ?? Enumerable.Empty<HorarioSemanalDetalle>())
                .Where(h => h.DiaSemana == diaIso)
                .ToList();

            if (bloques.Count == 0)
                return new List<HorarioDisponibleSlotVm>();

            var minInicio = bloques.Min(b => b.HoraInicio);
            var maxFin = bloques.Max(b => b.HoraFin);

            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var horaMinPermitida = esEspontaneo
                ? TimeOnly.FromDateTime(ahoraLocal.AddMinutes(-15))
                : TimeOnly.FromDateTime(ahoraLocal);

            var slots = new List<HorarioDisponibleSlotVm>();
            var cursor = minInicio.ToTimeSpan();
            var finDia = maxFin.ToTimeSpan();
            var duracionTs = TimeSpan.FromMinutes(duracionTotal);
            var stepTs = TimeSpan.FromMinutes(pasoMinutos);

            while (cursor.Add(duracionTs) <= finDia && cursor.Add(duracionTs) < TimeSpan.FromDays(1))
            {
                var hIni = TimeOnly.FromTimeSpan(cursor);
                var hFin = TimeOnly.FromTimeSpan(cursor.Add(duracionTs));
                cursor = cursor.Add(stepTs);

                if (fecha < hoyLocal)
                    continue;

                if (fecha == hoyLocal && hIni < horaMinPermitida)
                    continue;

                var todosPeluquerosLibres = true;
                foreach (var idPel in idsPeluqueros)
                {
                    var disp = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                        idPel,
                        fecha,
                        hIni,
                        hFin,
                        idTurnoExcluir);

                    if (!disp.EstaDisponible)
                    {
                        todosPeluquerosLibres = false;
                        break;
                    }
                }

                if (!todosPeluquerosLibres)
                    continue;

                var (eqOk, _, _) = await ValidarDisponibilidadEquipamientoAsync(
                    fecha,
                    hIni,
                    hFin,
                    validAsig,
                    idTurnoExcluir);

                if (!eqOk)
                    continue;

                slots.Add(new HorarioDisponibleSlotVm
                {
                    HoraInicio = hIni,
                    HoraFin = hFin,
                    Etiqueta = $"{hIni:HH:mm} - {hFin:HH:mm}",
                    Disponible = true
                });
            }

            return slots;
        }

        public async Task<TurnoSimulacionResultadoVm> SimularReservaAsync(
            TurnoSimulacionRequestDto dto,
            ActorTurnoContexto? actor = null)
        {
            var hoyLocal = HoySalonLocal();
            var resultado = new TurnoSimulacionResultadoVm();
            var fecha = dto.Fecha == default ? hoyLocal : dto.Fecha;
            resultado.EsReservaFutura = fecha > hoyLocal;

            var asignaciones = (dto.Asignaciones ?? new List<AsignacionServicioPeluqueroDto>())
                .Where(a => a.IdServicio > 0)
                .ToList();

            if (asignaciones.Count == 0)
            {
                resultado.MensajesDisponibilidad.Add("Debe seleccionar al menos un servicio activo.");
                return resultado;
            }

            if (asignaciones.Select(a => a.IdServicio).Distinct().Count() != asignaciones.Count)
            {
                resultado.MensajesDisponibilidad.Add("No se puede repetir un mismo servicio dentro del turno.");
                return resultado;
            }

            var idsServicios = asignaciones.Select(a => a.IdServicio).ToList();
            var serviciosDb = await _context.Servicios
                .AsNoTracking()
                .Where(s => idsServicios.Contains(s.Id_servicio) && s.Estado == EstadosRegistro.Activo)
                .ToListAsync();

            if (serviciosDb.Count != idsServicios.Count)
            {
                resultado.MensajesDisponibilidad.Add("Uno o más servicios seleccionados no existen o están inactivos.");
                return resultado;
            }

            resultado.DuracionTotalMinutos = serviciosDb.Sum(s => s.Duracion);
            resultado.Subtotal = Math.Round(serviciosDb.Sum(s => s.Precio), 2, MidpointRounding.AwayFromZero);

            var promosEval = await _promocionService.ObtenerPromocionesAplicablesAsync(
                fecha,
                idsServicios,
                dto.IdClienteExistente);

            // Diferenciar promociones personalizadas (ClientePromocion) de generales cuando no hay cliente identificado
            var idsAplicablesEval = promosEval.PromocionesAplicables.Select(p => p.IdPromocion).ToList();
            var personalizadasIds = idsAplicablesEval.Count == 0
                ? new HashSet<int>()
                : (await _context.ClientePromociones
                    .AsNoTracking()
                    .Where(cp => idsAplicablesEval.Contains(cp.IdPromocion))
                    .Select(cp => cp.IdPromocion)
                    .Distinct()
                    .ToListAsync()).ToHashSet();

            var aplicablesReales = new List<ResultadoEvaluacionPromocionVm>();
            foreach (var pEval in promosEval.PromocionesAplicables)
            {
                if (!personalizadasIds.Contains(pEval.IdPromocion))
                {
                    aplicablesReales.Add(pEval);
                    continue;
                }

                if (!dto.IdClienteExistente.HasValue || dto.IdClienteExistente.Value <= 0)
                {
                    resultado.PromocionesPendientesCliente.Add(new PromocionPendienteClienteVm
                    {
                        IdPromocion = pEval.IdPromocion,
                        NombrePromocion = pEval.NombrePromocion,
                        TipoDescuento = pEval.TipoDescuento,
                        ValorDescuento = pEval.ValorDescuento,
                        ImporteDescuentoEstimado = pEval.ImporteDescuento,
                        Motivo = "Promoción personalizada: seleccioná o identificá al cliente para verificar su disponibilidad."
                    });
                }
                else if (pEval.IdClientePromocionDisponible.HasValue)
                {
                    aplicablesReales.Add(pEval);
                }
                else
                {
                    pEval.MotivosRechazo.Add("El cliente seleccionado no posee esta promoción disponible en ClientePromocion.");
                    promosEval.PromocionesNoAplicables.Add(pEval);
                }
            }
            promosEval.PromocionesAplicables = aplicablesReales;
            resultado.EvaluacionPromociones = promosEval;

            if (dto.IdPromocionSeleccionada.HasValue && dto.IdPromocionSeleccionada.Value > 0)
            {
                var elegida = promosEval.PromocionesAplicables
                    .FirstOrDefault(p => p.IdPromocion == dto.IdPromocionSeleccionada.Value);

                if (elegida != null && elegida.EsAplicable)
                {
                    resultado.PromocionSeleccionadaEvaluada = elegida;
                    resultado.Descuento = elegida.ImporteDescuento;
                    resultado.TotalEstimado = elegida.ImporteFinal;
                }
                else
                {
                    var pendienteCli = resultado.PromocionesPendientesCliente
                        .FirstOrDefault(p => p.IdPromocion == dto.IdPromocionSeleccionada.Value);

                    var evalInd = await _promocionService.EvaluarPromocionAsync(
                        dto.IdPromocionSeleccionada.Value,
                        fecha,
                        idsServicios,
                        dto.IdClienteExistente,
                        requiereAsignacionCliente: personalizadasIds.Contains(dto.IdPromocionSeleccionada.Value));

                    resultado.PromocionSeleccionadaEvaluada = evalInd;
                    resultado.Descuento = 0m;
                    resultado.TotalEstimado = resultado.Subtotal;
                    resultado.PromocionSeleccionadaInvalidada = true;

                    var motivo = pendienteCli?.Motivo
                        ?? evalInd?.MotivosRechazo.FirstOrDefault()
                        ?? "La promoción seleccionada dejó de ser elegible para la configuración actual.";
                    resultado.MotivoPromocionInvalidada = motivo;
                    resultado.MensajesDisponibilidad.Add(motivo);
                }
            }
            else
            {
                resultado.Descuento = 0m;
                resultado.TotalEstimado = resultado.Subtotal;
            }

            var (insumos, confInsumos, advInsumos) = await ObtenerInsumosRequeridosParaServiciosAsync(idsServicios, fecha);
            resultado.InsumosRequeridos = insumos;
            resultado.ConflictosInsumos = confInsumos;
            resultado.StockInsumosSuficiente = confInsumos.Count == 0;
            resultado.AdvertenciasInsumos = advInsumos;

            if (dto.HoraInicio.HasValue)
            {
                resultado.HoraInicioEvaluada = dto.HoraInicio.Value;
                var finCalculadoTs = dto.HoraInicio.Value.ToTimeSpan().Add(TimeSpan.FromMinutes(resultado.DuracionTotalMinutos));
                if (finCalculadoTs >= TimeSpan.FromDays(1))
                {
                    resultado.MensajesDisponibilidad.Add("La duración total de los servicios excede las 23:59 del día seleccionado.");
                    return resultado;
                }

                resultado.HoraFinCalculada = TimeOnly.FromTimeSpan(finCalculadoTs);
                resultado.HoraFinEfectiva = dto.HoraFinManual ?? resultado.HoraFinCalculada;

                if (resultado.HoraFinEfectiva.Value <= dto.HoraInicio.Value)
                {
                    resultado.MensajesDisponibilidad.Add("La hora de finalización debe ser posterior a la hora de inicio.");
                }
                else if (resultado.HoraFinEfectiva.Value < resultado.HoraFinCalculada.Value)
                {
                    resultado.HoraFinMenorQueDuracionCalculada = true;
                }

                if (asignaciones.Any(a => a.IdPeluquero <= 0))
                {
                    resultado.MensajesDisponibilidad.Add("Debe asignar un peluquero habilitado para cada servicio.");
                }
                else if (resultado.HoraFinEfectiva.Value > dto.HoraInicio.Value)
                {
                    foreach (var asig in asignaciones)
                    {
                        if (actor != null && !actor.PuedeGestionarTodos && actor.IdPeluqueroPropio.HasValue && asig.IdPeluquero != actor.IdPeluqueroPropio.Value)
                        {
                            resultado.MensajesDisponibilidad.Add("Solo puede asignarse a sí mismo como peluquero.");
                            continue;
                        }

                        var habilitado = await _context.PeluqueroServicios
                            .AsNoTracking()
                            .AnyAsync(ps => ps.PeluqueroId == asig.IdPeluquero && ps.ServicioId == asig.IdServicio);

                        if (!habilitado)
                        {
                            var srv = serviciosDb.First(s => s.Id_servicio == asig.IdServicio);
                            resultado.MensajesDisponibilidad.Add($"El peluquero seleccionado no está habilitado para '{srv.Nombre}'.");
                            continue;
                        }

                        var disp = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                            asig.IdPeluquero,
                            fecha,
                            dto.HoraInicio.Value,
                            resultado.HoraFinEfectiva.Value,
                            dto.IdTurnoExcluir);

                        if (!disp.EstaDisponible && !string.IsNullOrWhiteSpace(disp.MotivoNoDisponible))
                            resultado.MensajesDisponibilidad.Add(disp.MotivoNoDisponible);
                    }

                    var (eqOk, eqConflictos, eqDetalle) = await ValidarDisponibilidadEquipamientoAsync(
                        fecha,
                        dto.HoraInicio.Value,
                        resultado.HoraFinEfectiva.Value,
                        asignaciones,
                        dto.IdTurnoExcluir);

                    resultado.EquipamientosRequeridos = eqDetalle;
                    if (!eqOk)
                        resultado.ConflictosEquipamiento.AddRange(eqConflictos);
                }
            }

            resultado.MensajesDisponibilidad = resultado.MensajesDisponibilidad.Distinct().ToList();
            resultado.ConflictosEquipamiento = resultado.ConflictosEquipamiento.Distinct().ToList();
            resultado.Valido = dto.HoraInicio.HasValue
                && resultado.HoraFinEfectiva.HasValue
                && resultado.MensajesDisponibilidad.Count == 0
                && resultado.ConflictosEquipamiento.Count == 0;

            return resultado;
        }

        // ------------------------------------------------------------------
        // Validar reserva / modificación (compartida)
        // ------------------------------------------------------------------
        private async Task<(ServiceResult? Error, List<Servicio> Servicios, TimeOnly HoraFinCalculada, TimeOnly HoraFinEfectiva, List<AsignacionServicioPeluqueroDto> AsignacionesNormalizadas)>
            ValidarEntradaReservaOEdicionAsync(
                int cantidadPersonas,
                bool esAtencionEspontanea,
                bool esEdicion,
                DateOnly fecha,
                TimeOnly horaInicio,
                TimeOnly? horaFinManual,
                bool confirmarDuracionMenor,
                List<AsignacionServicioPeluqueroDto>? asignacionesRaw,
                ActorTurnoContexto? actor,
                bool permitirHoraPasadaEdicion = true)
        {
            if (cantidadPersonas <= 0)
                return (ServiceResult.Fail("La cantidad de personas debe ser al menos 1.", "CantidadPersonas"), new(), default, default, new());

            if (cantidadPersonas > 1)
            {
                return (ServiceResult.Fail(
                    "El modelo de datos vigente admite una única persona (un cliente) por turno y clave única por combinación (peluquero, turno, servicio). Para múltiples personas debe registrarse un turno individual por cada una.",
                    "CantidadPersonas"), new(), default, default, new());
            }

            var asignaciones = (asignacionesRaw ?? new List<AsignacionServicioPeluqueroDto>())
                .Where(a => a.IdServicio > 0 || a.IdPeluquero > 0)
                .ToList();

            if (asignaciones.Count == 0)
                return (ServiceResult.Fail("Debe seleccionar al menos un servicio activo y asignar un peluquero.", "Asignaciones"), new(), default, default, new());

            if (asignaciones.Any(a => a.IdServicio <= 0 || a.IdPeluquero <= 0))
                return (ServiceResult.Fail("Todos los servicios seleccionados deben tener un peluquero asignado.", "Asignaciones"), new(), default, default, new());

            if (asignaciones.Select(a => a.IdServicio).Distinct().Count() != asignaciones.Count)
                return (ServiceResult.Fail("No se permite repetir un mismo servicio dentro de un mismo turno.", "Asignaciones"), new(), default, default, new());

            if (actor != null && !actor.PuedeGestionarTodos)
            {
                if (!actor.IdPeluqueroPropio.HasValue || asignaciones.Any(a => a.IdPeluquero != actor.IdPeluqueroPropio.Value))
                {
                    return (ServiceResult.Fail("Como peluquero sin permiso global, solo puede asignar servicios a su propio usuario.", "Asignaciones"), new(), default, default, new());
                }
            }

            var idsServicios = asignaciones.Select(a => a.IdServicio).ToList();
            var serviciosDb = await _context.Servicios
                .AsNoTracking()
                .Where(s => idsServicios.Contains(s.Id_servicio))
                .ToListAsync();

            if (serviciosDb.Count != idsServicios.Count)
                return (ServiceResult.Fail("Uno o más servicios seleccionados no existen.", "Asignaciones"), new(), default, default, new());

            foreach (var srv in serviciosDb)
            {
                if (srv.Estado != EstadosRegistro.Activo)
                    return (ServiceResult.Fail($"El servicio '{srv.Nombre}' se encuentra inactivo.", "Asignaciones"), new(), default, default, new());

                if (srv.Duracion <= 0 || srv.Precio <= 0m)
                    return (ServiceResult.Fail($"El servicio '{srv.Nombre}' tiene duración o precio inválido.", "Asignaciones"), new(), default, default, new());
            }

            if (fecha == default)
                return (ServiceResult.Fail("La fecha del turno es obligatoria.", "Fecha"), new(), default, default, new());

            var duracionTotal = serviciosDb.Sum(s => s.Duracion);
            var finTs = horaInicio.ToTimeSpan().Add(TimeSpan.FromMinutes(duracionTotal));
            if (finTs >= TimeSpan.FromDays(1))
                return (ServiceResult.Fail("La duración acumulada de los servicios supera el cierre del día (23:59).", "HoraInicio"), new(), default, default, new());

            var horaFinCalculada = TimeOnly.FromTimeSpan(finTs);
            var horaFinEfectiva = horaFinManual ?? horaFinCalculada;

            if (horaFinEfectiva <= horaInicio)
                return (ServiceResult.Fail("La hora de finalización debe ser posterior a la hora de inicio.", "HoraFinManual"), new(), default, default, new());

            if (horaFinEfectiva < horaFinCalculada && !confirmarDuracionMenor)
            {
                return (ServiceResult.Fail(
                    $"La hora de finalización ingresada ({horaFinEfectiva:HH:mm}) es menor a la duración estimada de los servicios ({duracionTotal} min, fin estimado {horaFinCalculada:HH:mm}). Confirme si desea mantener esa duración reducida.",
                    "ConfirmarDuracionMenor"), new(), default, default, new());
            }

            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var inicioLocal = fecha.ToDateTime(horaInicio);
            var finLocal = fecha.ToDateTime(horaFinEfectiva);

            if (esAtencionEspontanea)
            {
                if (fecha != hoyLocal)
                    return (ServiceResult.Fail("Una atención espontánea debe registrarse para la fecha actual.", "Fecha"), new(), default, default, new());

                if (inicioLocal < ahoraLocal.AddMinutes(-20) || finLocal <= ahoraLocal.AddMinutes(-5))
                    return (ServiceResult.Fail("El horario indicado para la atención espontánea ya transcurrió.", "HoraInicio"), new(), default, default, new());
            }
            else if (!esEdicion)
            {
                if (fecha < hoyLocal || (fecha == hoyLocal && inicioLocal < ahoraLocal.AddMinutes(-1)))
                    return (ServiceResult.Fail("No se pueden reservar turnos con fecha u hora pasada.", "Fecha"), new(), default, default, new());
            }
            else
            {
                if (fecha < hoyLocal)
                    return (ServiceResult.Fail("No se puede reprogramar un turno a una fecha pasada.", "Fecha"), new(), default, default, new());

                if (!permitirHoraPasadaEdicion && fecha == hoyLocal && inicioLocal < ahoraLocal.AddMinutes(-1))
                    return (ServiceResult.Fail("No se puede reprogramar un turno a un horario pasado.", "Fecha"), new(), default, default, new());
            }

            return (null, serviciosDb, horaFinCalculada, horaFinEfectiva, asignaciones);
        }

        // ------------------------------------------------------------------
        // UC-02: Reservar turno (anticipada o espontánea)
        // ------------------------------------------------------------------
        public async Task<ServiceResult<Turno>> ReservarTurnoAsync(TurnoCrearDto dto, int idUsuarioOperador)
        {
            var actor = await ObtenerContextoActorAsync(idUsuarioOperador);
            if (actor == null)
                return ServiceResult<Turno>.Fail("No posee autorización para gestionar turnos.");

            var valid = await ValidarEntradaReservaOEdicionAsync(
                dto.CantidadPersonas,
                dto.EsAtencionEspontanea,
                esEdicion: false,
                dto.Fecha,
                dto.HoraInicio,
                dto.HoraFinManual,
                dto.ConfirmarDuracionMenor,
                dto.Asignaciones,
                actor);

            if (valid.Error != null)
                return ServiceResult<Turno>.Fail(valid.Error.Message, valid.Error.FieldErrors.Keys.FirstOrDefault());

            var asignaciones = valid.AsignacionesNormalizadas;
            var idsPeluqueros = asignaciones.Select(a => a.IdPeluquero).Distinct().ToList();
            var idsServicios = asignaciones.Select(a => a.IdServicio).Distinct().ToList();
            var reqEquipamiento = await CalcularRequerimientosEquipamientoTurnoAsync(asignaciones);

            var lockKeys = new List<long>();
            lockKeys.AddRange(idsPeluqueros.Select(idP => BuildPeluqueroDiaLockKey(idP, dto.Fecha)));
            lockKeys.AddRange(reqEquipamiento.Keys.Select(idEq => BuildEquipamientoDiaLockKey(idEq, dto.Fecha)));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLocksAdvisoryAsync(lockKeys);

                // Re-verificación estricta dentro de la transacción y bajo lock en PostgreSQL
                foreach (var asig in asignaciones)
                {
                    var habilitado = await _context.PeluqueroServicios
                        .AsNoTracking()
                        .AnyAsync(ps => ps.PeluqueroId == asig.IdPeluquero && ps.ServicioId == asig.IdServicio);

                    if (!habilitado)
                    {
                        await tx.RollbackAsync();
                        var srvNombre = valid.Servicios.First(s => s.Id_servicio == asig.IdServicio).Nombre;
                        return ServiceResult<Turno>.Fail($"El peluquero seleccionado no está habilitado para prestar '{srvNombre}'.");
                    }

                    var disp = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                        asig.IdPeluquero,
                        dto.Fecha,
                        dto.HoraInicio,
                        valid.HoraFinEfectiva);

                    if (!disp.EstaDisponible)
                    {
                        await tx.RollbackAsync();
                        return ServiceResult<Turno>.Fail(disp.MotivoNoDisponible ?? "El peluquero no posee disponibilidad en la franja seleccionada.");
                    }
                }

                var (eqOk, eqConflictos, _) = await ValidarDisponibilidadEquipamientoAsync(
                    dto.Fecha,
                    dto.HoraInicio,
                    valid.HoraFinEfectiva,
                    asignaciones);

                if (!eqOk)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail(eqConflictos.First());
                }

                if (dto.EsAtencionEspontanea)
                {
                    var (_, confInsumos, _) = await ObtenerInsumosRequeridosParaServiciosAsync(idsServicios, dto.Fecha);
                    if (confInsumos.Count > 0)
                    {
                        await tx.RollbackAsync();
                        return ServiceResult<Turno>.Fail(confInsumos.First());
                    }
                }

                var cliRes = await _clienteService.IdentificarOCrearClienteEnTransaccionAsync(
                    dto.IdClienteExistente,
                    dto.ClienteNombre,
                    dto.ClienteApellido,
                    dto.ClienteTelefono,
                    dto.ClienteDni);

                if (!cliRes.Succeeded || cliRes.Data == null)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return ServiceResult<Turno>.Fail(cliRes.Message, cliRes.FieldErrors.Keys.FirstOrDefault());
                }

                var cliente = cliRes.Data;

                ResultadoEvaluacionPromocionVm? promoEval = null;
                ClientePromocion? clientePromoAReservar = null;
                if (dto.IdPromocionSeleccionada.HasValue && dto.IdPromocionSeleccionada.Value > 0)
                {
                    var esPromoPersonalizada = await _context.ClientePromociones
                        .AsNoTracking()
                        .AnyAsync(cp => cp.IdPromocion == dto.IdPromocionSeleccionada.Value);

                    promoEval = await _promocionService.EvaluarPromocionAsync(
                        dto.IdPromocionSeleccionada.Value,
                        dto.Fecha,
                        idsServicios,
                        cliente.Id,
                        requiereAsignacionCliente: esPromoPersonalizada);

                    if (promoEval == null || !promoEval.EsAplicable)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<Turno>.Fail(
                            promoEval?.MotivosRechazo.FirstOrDefault() ?? "La promoción seleccionada no es válida para este turno.",
                            nameof(dto.IdPromocionSeleccionada));
                    }

                    clientePromoAReservar = await BuscarClientePromocionDisponibleAsync(
                        dto.IdPromocionSeleccionada.Value,
                        cliente.Id);
                }

                var estadoInicial = dto.EsAtencionEspontanea ? EstadosTurno.EnProceso : EstadosTurno.Reservado;
                var turno = new Turno
                {
                    IdCliente = cliente.Id,
                    Fecha = dto.Fecha,
                    Hora_Inicio = dto.HoraInicio,
                    Hora_Fin = valid.HoraFinEfectiva,
                    Estado = estadoInicial,
                    Observacion = TrimOrNull(dto.Observacion)
                };

                _context.Turnos.Add(turno);
                await _context.SaveChangesAsync();

                foreach (var asig in asignaciones)
                {
                    _context.TurnoDetalles.Add(new TurnoDetalles
                    {
                        Id_Turno = turno.Id_Turno,
                        Id_Servicio = asig.IdServicio,
                        Id_Peluquero = asig.IdPeluquero
                    });
                }

                if (clientePromoAReservar != null)
                {
                    clientePromoAReservar.IdTurno = turno.Id_Turno;
                    clientePromoAReservar.Estado = EstadosClientePromocion.Reservada;
                }

                var modalText = dto.EsAtencionEspontanea ? "atención espontánea" : "reserva anticipada";
                var promoInfo = promoEval != null ? $", Promoción #{promoEval.IdPromocion} (-${promoEval.ImporteDescuento:N2})" : string.Empty;

                _auditoriaService.AgregarSinGuardar(
                    actor.IdUsuario,
                    "Alta",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    $"Alta de turno #{turno.Id_Turno} ({modalText}) para cliente #{cliente.Id} el {turno.Fecha:yyyy-MM-dd} {turno.Hora_Inicio:HH:mm}-{turno.Hora_Fin:HH:mm} (Estado: {turno.Estado}, Servicios: {asignaciones.Count}{promoInfo}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Turno>.Ok(
                    turno,
                    dto.EsAtencionEspontanea
                        ? $"Atención espontánea #{turno.Id_Turno} iniciada correctamente."
                        : $"Turno #{turno.Id_Turno} reservado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Turno>.Fail("No se pudo registrar el turno debido a un error interno o de concurrencia. No se guardaron cambios.");
            }
        }

        // ------------------------------------------------------------------
        // UC-04: Modificar turno
        // ------------------------------------------------------------------
        public async Task<ServiceResult<Turno>> ModificarTurnoAsync(TurnoEditarDto dto, int idUsuarioOperador)
        {
            var actor = await ObtenerContextoActorAsync(idUsuarioOperador);
            if (actor == null)
                return ServiceResult<Turno>.Fail("No posee autorización para gestionar turnos.");

            if (dto.IdTurno <= 0)
                return ServiceResult<Turno>.Fail("Identificador de turno inválido.");

            var valid = await ValidarEntradaReservaOEdicionAsync(
                dto.CantidadPersonas,
                esAtencionEspontanea: false,
                esEdicion: true,
                dto.Fecha,
                dto.HoraInicio,
                dto.HoraFinManual,
                dto.ConfirmarDuracionMenor,
                dto.Asignaciones,
                actor);

            if (valid.Error != null)
                return ServiceResult<Turno>.Fail(valid.Error.Message, valid.Error.FieldErrors.Keys.FirstOrDefault());

            var asignaciones = valid.AsignacionesNormalizadas;
            var idsPeluquerosNuevos = asignaciones.Select(a => a.IdPeluquero).Distinct().ToList();
            var idsServiciosNuevos = asignaciones.Select(a => a.IdServicio).Distinct().ToList();
            var reqEquipamiento = await CalcularRequerimientosEquipamientoTurnoAsync(asignaciones);

            var lockKeys = new List<long> { BuildTurnoLockKey(dto.IdTurno) };
            lockKeys.AddRange(idsPeluquerosNuevos.Select(idP => BuildPeluqueroDiaLockKey(idP, dto.Fecha)));
            lockKeys.AddRange(reqEquipamiento.Keys.Select(idEq => BuildEquipamientoDiaLockKey(idEq, dto.Fecha)));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLocksAdvisoryAsync(lockKeys);

                var turno = await _context.Turnos
                    .Include(t => t.Detalles)
                    .Include(t => t.ClientePromociones)
                    .Include(t => t.Ventas)
                    .FirstOrDefaultAsync(t => t.Id_Turno == dto.IdTurno);

                if (turno == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El turno indicado no existe.");
                }

                var peluquerosActuales = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Id_Peluquero)
                    .Distinct()
                    .ToList();

                if (!ActorPuedeGestionarTurno(actor, peluquerosActuales))
                {
                    await tx.RollbackAsync();
                    await _auditoriaService.RegistrarAsync(
                        actor.IdUsuario,
                        "AccesoDenegado",
                        "Turno",
                        ResultadosAuditoria.Error,
                        $"Intento no autorizado de modificar turno #{turno.Id_Turno} por usuario #{actor.IdUsuario}.");
                    return ServiceResult<Turno>.Fail("No tiene permisos para modificar este turno porque pertenece o involucra a otros peluqueros.");
                }

                if (!EstadosTurno.EsActivo(turno.Estado))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail($"No se puede modificar un turno en estado '{turno.Estado}'.");
                }

                if (turno.Ventas?.Any(v => v.Estado != EstadosVentaTurno.Anulada) == true)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("No se puede modificar un turno que ya posee una venta registrada.");
                }

                // Locks en peluqueros y fecha original si cambiaron
                var locksExtras = peluquerosActuales
                    .Select(idP => BuildPeluqueroDiaLockKey(idP, turno.Fecha))
                    .Where(k => !lockKeys.Contains(k))
                    .ToList();
                if (locksExtras.Count > 0)
                    await AdquirirLocksAdvisoryAsync(locksExtras);

                foreach (var asig in asignaciones)
                {
                    var habilitado = await _context.PeluqueroServicios
                        .AsNoTracking()
                        .AnyAsync(ps => ps.PeluqueroId == asig.IdPeluquero && ps.ServicioId == asig.IdServicio);

                    if (!habilitado)
                    {
                        await tx.RollbackAsync();
                        var srvNombre = valid.Servicios.First(s => s.Id_servicio == asig.IdServicio).Nombre;
                        return ServiceResult<Turno>.Fail($"El peluquero seleccionado no está habilitado para prestar '{srvNombre}'.");
                    }

                    var disp = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                        asig.IdPeluquero,
                        dto.Fecha,
                        dto.HoraInicio,
                        valid.HoraFinEfectiva,
                        idTurnoExcluir: turno.Id_Turno);

                    if (!disp.EstaDisponible)
                    {
                        await tx.RollbackAsync();
                        return ServiceResult<Turno>.Fail(disp.MotivoNoDisponible ?? "Conflicto horario con la disponibilidad del peluquero.");
                    }
                }

                var (eqOk, eqConflictos, _) = await ValidarDisponibilidadEquipamientoAsync(
                    dto.Fecha,
                    dto.HoraInicio,
                    valid.HoraFinEfectiva,
                    asignaciones,
                    idTurnoExcluir: turno.Id_Turno);

                if (!eqOk)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail(eqConflictos.First());
                }

                var clienteIdObjetivo = dto.IdClienteExistente ?? turno.IdCliente;
                var cliRes = await _clienteService.IdentificarOCrearClienteEnTransaccionAsync(
                    clienteIdObjetivo > 0 ? clienteIdObjetivo : null,
                    dto.ClienteNombre,
                    dto.ClienteApellido,
                    dto.ClienteTelefono,
                    dto.ClienteDni);

                if (!cliRes.Succeeded || cliRes.Data == null)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return ServiceResult<Turno>.Fail(cliRes.Message, cliRes.FieldErrors.Keys.FirstOrDefault());
                }

                // Re-evaluación de promociones y liberación de asignación previa si cambia
                var promosReservadasPrevias = (turno.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                    .Where(cp => cp.Estado == EstadosClientePromocion.Reservada)
                    .ToList();

                ResultadoEvaluacionPromocionVm? nuevaEval = null;
                if (dto.IdPromocionSeleccionada.HasValue && dto.IdPromocionSeleccionada.Value > 0)
                {
                    // Liberar temporalmente en memoria si la misma promo estaba reservada para este turno
                    foreach (var cpPrev in promosReservadasPrevias.Where(cp => cp.IdPromocion == dto.IdPromocionSeleccionada.Value && cp.IdCliente == cliRes.Data.Id))
                    {
                        cpPrev.IdTurno = null;
                        cpPrev.Estado = EstadosClientePromocion.Disponible;
                        await _context.SaveChangesAsync();
                    }

                    var esPromoPersonalizadaEdit = await _context.ClientePromociones
                        .AsNoTracking()
                        .AnyAsync(cp => cp.IdPromocion == dto.IdPromocionSeleccionada.Value);

                    nuevaEval = await _promocionService.EvaluarPromocionAsync(
                        dto.IdPromocionSeleccionada.Value,
                        dto.Fecha,
                        idsServiciosNuevos,
                        cliRes.Data.Id,
                        requiereAsignacionCliente: esPromoPersonalizadaEdit);

                    if (nuevaEval == null || !nuevaEval.EsAplicable)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<Turno>.Fail(
                            nuevaEval?.MotivosRechazo.FirstOrDefault() ?? "La promoción seleccionada dejó de ser aplicable tras la modificación.",
                            nameof(dto.IdPromocionSeleccionada));
                    }
                }

                foreach (var cpPrev in promosReservadasPrevias)
                {
                    if (nuevaEval == null || cpPrev.IdPromocion != nuevaEval.IdPromocion || cpPrev.IdCliente != cliRes.Data.Id)
                    {
                        cpPrev.IdTurno = null;
                        cpPrev.Estado = EstadosClientePromocion.Disponible;
                    }
                }

                if (nuevaEval != null && nuevaEval.EsAplicable)
                {
                    var cpNueva = await BuscarClientePromocionDisponibleAsync(
                        nuevaEval.IdPromocion,
                        cliRes.Data.Id);
                    if (cpNueva != null)
                    {
                        cpNueva.IdTurno = turno.Id_Turno;
                        cpNueva.Estado = EstadosClientePromocion.Reservada;
                    }
                }

                turno.IdCliente = cliRes.Data.Id;
                turno.Fecha = dto.Fecha;
                turno.Hora_Inicio = dto.HoraInicio;
                turno.Hora_Fin = valid.HoraFinEfectiva;
                turno.Observacion = TrimOrNull(dto.Observacion);

                var detallesActuales = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>()).ToList();
                _context.TurnoDetalles.RemoveRange(detallesActuales);
                await _context.SaveChangesAsync();

                foreach (var asig in asignaciones)
                {
                    _context.TurnoDetalles.Add(new TurnoDetalles
                    {
                        Id_Turno = turno.Id_Turno,
                        Id_Servicio = asig.IdServicio,
                        Id_Peluquero = asig.IdPeluquero
                    });
                }

                _auditoriaService.AgregarSinGuardar(
                    actor.IdUsuario,
                    "Modificacion",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    $"Modificación de turno #{turno.Id_Turno}: Fecha {turno.Fecha:yyyy-MM-dd} {turno.Hora_Inicio:HH:mm}-{turno.Hora_Fin:HH:mm}, Cliente #{turno.IdCliente}, Servicios: {asignaciones.Count}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Turno>.Ok(turno, $"Turno #{turno.Id_Turno} modificado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Turno>.Fail("No se pudo modificar el turno. Se conservó la reserva original.");
            }
        }

        // ------------------------------------------------------------------
        // UC-05: Cancelar turno (baja lógica de estado sin descuento de insumos)
        // ------------------------------------------------------------------
        public async Task<ServiceResult<Turno>> CancelarTurnoAsync(
            int idTurno,
            int idUsuarioOperador,
            string? motivo = null)
        {
            var actor = await ObtenerContextoActorAsync(idUsuarioOperador);
            if (actor == null)
                return ServiceResult<Turno>.Fail("No posee autorización para gestionar turnos.");

            if (idTurno <= 0)
                return ServiceResult<Turno>.Fail("Identificador de turno inválido.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLocksAdvisoryAsync([BuildTurnoLockKey(idTurno)]);

                var turno = await _context.Turnos
                    .Include(t => t.Detalles)
                    .Include(t => t.ClientePromociones)
                    .FirstOrDefaultAsync(t => t.Id_Turno == idTurno);

                if (turno == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El turno indicado no existe.");
                }

                var peluqueros = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Id_Peluquero)
                    .Distinct()
                    .ToList();

                if (!ActorPuedeGestionarTurno(actor, peluqueros))
                {
                    await tx.RollbackAsync();
                    await _auditoriaService.RegistrarAsync(
                        actor.IdUsuario,
                        "AccesoDenegado",
                        "Turno",
                        ResultadosAuditoria.Error,
                        $"Intento no autorizado de cancelar turno #{turno.Id_Turno} por usuario #{actor.IdUsuario}.");
                    return ServiceResult<Turno>.Fail("No tiene permisos para cancelar este turno.");
                }

                if (turno.Estado == EstadosTurno.Cancelado)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El turno ya se encuentra cancelado.");
                }

                if (!EstadosTurno.EsActivo(turno.Estado))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail($"No se puede cancelar un turno en estado '{turno.Estado}'.");
                }

                turno.Estado = EstadosTurno.Cancelado;
                var motivoLimpio = TrimOrNull(motivo);
                if (!string.IsNullOrWhiteSpace(motivoLimpio))
                {
                    turno.Observacion = string.IsNullOrWhiteSpace(turno.Observacion)
                        ? $"[Cancelación] {motivoLimpio}"
                        : $"{turno.Observacion} | [Cancelación] {motivoLimpio}";
                }

                foreach (var cp in (turno.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                    .Where(c => c.Estado == EstadosClientePromocion.Reservada))
                {
                    cp.IdTurno = null;
                    cp.Estado = EstadosClientePromocion.Disponible;
                }

                _auditoriaService.AgregarSinGuardar(
                    actor.IdUsuario,
                    "Cancelacion",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    $"Cancelación lógica del turno #{turno.Id_Turno} ({turno.Fecha:yyyy-MM-dd} {turno.Hora_Inicio:HH:mm}-{turno.Hora_Fin:HH:mm}).{(motivoLimpio != null ? $" Motivo: {motivoLimpio}" : string.Empty)}");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Turno>.Ok(turno, $"Turno #{turno.Id_Turno} cancelado correctamente. El horario y los recursos fueron liberados.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Turno>.Fail("No se pudo cancelar el turno.");
            }
        }

        // ------------------------------------------------------------------
        // Transiciones operativas (Confirmar, Iniciar atención, Ausente)
        // ------------------------------------------------------------------
        public async Task<ServiceResult<Turno>> CambiarEstadoOperativoAsync(
            int idTurno,
            string nuevoEstadoRaw,
            int idUsuarioOperador)
        {
            var actor = await ObtenerContextoActorAsync(idUsuarioOperador);
            if (actor == null)
                return ServiceResult<Turno>.Fail("No posee autorización para gestionar turnos.");

            var nuevoEstado = EstadosTurno.Normalizar(nuevoEstadoRaw);
            if (nuevoEstado is not (EstadosTurno.Confirmado or EstadosTurno.EnProceso or EstadosTurno.Ausente))
                return ServiceResult<Turno>.Fail("Transición operativa no admitida por esta operación.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLocksAdvisoryAsync([BuildTurnoLockKey(idTurno)]);

                var turno = await _context.Turnos
                    .Include(t => t.Detalles)
                    .Include(t => t.ClientePromociones)
                    .FirstOrDefaultAsync(t => t.Id_Turno == idTurno);

                if (turno == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El turno indicado no existe.");
                }

                var peluqueros = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Id_Peluquero)
                    .Distinct()
                    .ToList();

                if (!ActorPuedeGestionarTurno(actor, peluqueros))
                {
                    await tx.RollbackAsync();
                    await _auditoriaService.RegistrarAsync(
                        actor.IdUsuario,
                        "AccesoDenegado",
                        "Turno",
                        ResultadosAuditoria.Error,
                        $"Intento no autorizado de cambiar estado del turno #{turno.Id_Turno} a '{nuevoEstado}'.");
                    return ServiceResult<Turno>.Fail("No tiene permisos para operar sobre este turno.");
                }

                var estadoActual = EstadosTurno.Normalizar(turno.Estado) ?? turno.Estado;
                var transicionValida = (estadoActual, nuevoEstado) switch
                {
                    (EstadosTurno.Reservado, EstadosTurno.Confirmado) => true,
                    (EstadosTurno.Reservado, EstadosTurno.EnProceso) => true,
                    (EstadosTurno.Confirmado, EstadosTurno.EnProceso) => true,
                    (EstadosTurno.Reservado, EstadosTurno.Ausente) => true,
                    (EstadosTurno.Confirmado, EstadosTurno.Ausente) => true,
                    _ => false
                };

                if (!transicionValida)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail($"No es válido pasar un turno desde '{estadoActual}' a '{nuevoEstado}'.");
                }

                turno.Estado = nuevoEstado;
                if (nuevoEstado == EstadosTurno.Ausente)
                {
                    foreach (var cp in (turno.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                        .Where(c => c.Estado == EstadosClientePromocion.Reservada))
                    {
                        cp.IdTurno = null;
                        cp.Estado = EstadosClientePromocion.Disponible;
                    }
                }

                _auditoriaService.AgregarSinGuardar(
                    actor.IdUsuario,
                    "CambioEstado",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    $"Turno #{turno.Id_Turno}: transición '{estadoActual}' -> '{nuevoEstado}'.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Turno>.Ok(turno, $"Estado del turno #{turno.Id_Turno} actualizado a '{nuevoEstado}'.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Turno>.Fail("No se pudo actualizar el estado del turno.");
            }
        }

        // ------------------------------------------------------------------
        // UC-03: Registrar turno (finalización, tardanza, consumo inventario, venta)
        // ------------------------------------------------------------------
        public async Task<ServiceResult<TurnoDetalleVm>> RegistrarTurnoAsync(
            TurnoRegistrarFinalizacionDto dto,
            int idUsuarioOperador)
        {
            var actor = await ObtenerContextoActorAsync(idUsuarioOperador);
            if (actor == null)
                return ServiceResult<TurnoDetalleVm>.Fail("No posee autorización para registrar turnos.");

            if (dto.IdTurno <= 0)
                return ServiceResult<TurnoDetalleVm>.Fail("Identificador de turno inválido.");

            if (dto.Sena < 0m)
                return ServiceResult<TurnoDetalleVm>.Fail("El importe de seña no puede ser negativo.", nameof(dto.Sena));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLocksAdvisoryAsync([BuildTurnoLockKey(dto.IdTurno)]);

                var turno = await _context.Turnos
                    .Include(t => t.Detalles!)
                        .ThenInclude(d => d.Servicio)
                    .Include(t => t.ClientePromociones)
                    .Include(t => t.Ventas)
                    .FirstOrDefaultAsync(t => t.Id_Turno == dto.IdTurno);

                if (turno == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<TurnoDetalleVm>.Fail("El turno indicado no existe.");
                }

                var peluqueros = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Id_Peluquero)
                    .Distinct()
                    .ToList();

                if (!ActorPuedeGestionarTurno(actor, peluqueros))
                {
                    await tx.RollbackAsync();
                    await _auditoriaService.RegistrarAsync(
                        actor.IdUsuario,
                        "AccesoDenegado",
                        "Turno",
                        ResultadosAuditoria.Error,
                        $"Intento no autorizado de finalizar turno #{turno.Id_Turno} por usuario #{actor.IdUsuario}.");
                    return ServiceResult<TurnoDetalleVm>.Fail("No tiene permisos para registrar la finalización de este turno.");
                }

                if (EstadosTurno.EsFinalizado(turno.Estado) || turno.Ventas?.Any(v => v.Estado != EstadosVentaTurno.Anulada) == true)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<TurnoDetalleVm>.Fail("El turno ya fue finalizado previamente; no se permite doble registro ni doble descuento de inventario.");
                }

                if (!EstadosTurno.EsActivo(turno.Estado))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<TurnoDetalleVm>.Fail($"No se puede finalizar un turno en estado '{turno.Estado}'.");
                }

                var detalles = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>()).ToList();
                if (detalles.Count == 0 || detalles.Any(d => d.Servicio == null))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<TurnoDetalleVm>.Fail("El turno no posee servicios válidos asociados.");
                }

                var previstaInicio = turno.Fecha.ToDateTime(turno.Hora_Inicio);
                var previstaFin = turno.Fecha.ToDateTime(turno.Hora_Fin);
                var realFin = dto.FechaFinReal.ToDateTime(dto.HoraFinReal);

                if (realFin < previstaInicio)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<TurnoDetalleVm>.Fail(
                        "La fecha y hora real de finalización no puede ser anterior al inicio del turno.",
                        nameof(dto.HoraFinReal));
                }

                var toleranciaLimite = previstaFin.AddMinutes(5);
                var estadoFinal = realFin <= toleranciaLimite
                    ? EstadosTurno.Concluido
                    : EstadosTurno.ConcluidoConTardanza;

                // Agregación y consumo transaccional de insumos
                var idsServicios = detalles.Select(d => d.Id_Servicio).Distinct().ToList();
                var recetas = await _context.ServicioInsumo
                    .AsNoTracking()
                    .Where(si => idsServicios.Contains(si.Id_Servicio) && si.Cantidad_Estimada > 0m)
                    .ToListAsync();

                var consumosPorTipo = recetas
                    .GroupBy(si => si.Id_TipoInsumo)
                    .Select(g => new
                    {
                        IdTipoInsumo = g.Key,
                        CantidadTotal = Math.Round(g.Sum(x => x.Cantidad_Estimada), 3, MidpointRounding.AwayFromZero)
                    })
                    .OrderBy(x => x.IdTipoInsumo)
                    .ToList();

                if (consumosPorTipo.Count > 0)
                {
                    await AdquirirLocksAdvisoryAsync(consumosPorTipo.Select(c => BuildTipoInsumoLockKey(c.IdTipoInsumo)));

                    var fechaOpLocal = dto.FechaFinReal;
                    foreach (var item in consumosPorTipo)
                    {
                        var consRes = await _inventarioService.ConsumirTipoInsumoEnTransaccionAsync(
                            item.IdTipoInsumo,
                            item.CantidadTotal,
                            actor.IdUsuario,
                            $"Finalización de turno #{turno.Id_Turno}",
                            fechaOpLocal);

                        if (!consRes.Succeeded)
                        {
                            await tx.RollbackAsync();
                            _context.ChangeTracker.Clear();
                            return ServiceResult<TurnoDetalleVm>.Fail(consRes.Message);
                        }
                    }
                }

                // Promoción aplicable y cálculo económico
                var subtotal = Math.Round(detalles.Sum(d => d.Servicio!.Precio), 2, MidpointRounding.AwayFromZero);
                var promosReservadas = (turno.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                    .Where(cp => cp.Estado == EstadosClientePromocion.Reservada)
                    .ToList();

                int? idPromoObjetivo = dto.IdPromocionAplicar;
                if (!idPromoObjetivo.HasValue && promosReservadas.Count == 1)
                    idPromoObjetivo = promosReservadas[0].IdPromocion;

                decimal descuento = 0m;
                ClientePromocion? cpUtilizada = null;
                if (idPromoObjetivo.HasValue && idPromoObjetivo.Value > 0)
                {
                    foreach (var cpRes in promosReservadas.Where(c => c.IdPromocion == idPromoObjetivo.Value))
                    {
                        cpRes.IdTurno = null;
                        cpRes.Estado = EstadosClientePromocion.Disponible;
                        await _context.SaveChangesAsync();
                    }

                    var evalPromo = await _promocionService.EvaluarPromocionAsync(
                        idPromoObjetivo.Value,
                        turno.Fecha,
                        idsServicios,
                        turno.IdCliente,
                        requiereAsignacionCliente: false);

                    if (evalPromo == null || !evalPromo.EsAplicable)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<TurnoDetalleVm>.Fail(
                            evalPromo?.MotivosRechazo.FirstOrDefault() ?? "La promoción indicada no resulta aplicable para finalizar este turno.",
                            nameof(dto.IdPromocionAplicar));
                    }

                    descuento = evalPromo.ImporteDescuento;
                    cpUtilizada = await BuscarClientePromocionDisponibleAsync(
                        evalPromo.IdPromocion,
                        turno.IdCliente);
                }

                var total = Math.Round(subtotal - descuento, 2, MidpointRounding.AwayFromZero);
                var sena = Math.Round(dto.Sena, 2, MidpointRounding.AwayFromZero);
                if (sena > total)
                {
                    await tx.RollbackAsync();
                    _context.ChangeTracker.Clear();
                    return ServiceResult<TurnoDetalleVm>.Fail(
                        $"La seña ingresada (${sena:N2}) no puede superar el total del turno (${total:N2}).",
                        nameof(dto.Sena));
                }

                foreach (var cp in promosReservadas)
                {
                    if (cpUtilizada == null || cp.IdClientePromocion != cpUtilizada.IdClientePromocion)
                    {
                        cp.IdTurno = null;
                        cp.Estado = EstadosClientePromocion.Disponible;
                    }
                }

                if (cpUtilizada != null)
                {
                    cpUtilizada.IdTurno = turno.Id_Turno;
                    cpUtilizada.Estado = EstadosClientePromocion.Utilizada;
                }

                // Se preserva turno.Hora_Fin prevista; solo se actualiza Estado y opcionalmente Observacion
                turno.Estado = estadoFinal;
                var obsFinal = TrimOrNull(dto.ObservacionFinal);
                if (!string.IsNullOrWhiteSpace(obsFinal))
                {
                    turno.Observacion = string.IsNullOrWhiteSpace(turno.Observacion)
                        ? obsFinal
                        : $"{turno.Observacion} | {obsFinal}";
                }

                var ahoraUtc = DateTime.UtcNow;
                var ahoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(ahoraUtc);
                var comprobante = TrimOrNull(dto.Comprobante)
                    ?? $"TRN-{turno.Id_Turno:D6}-{ahoraLocal:yyyyMMddHHmm}";

                var venta = new VentaTurno
                {
                    IdTurno = turno.Id_Turno,
                    Comprobante = comprobante,
                    Seña = sena,
                    FechaHora = ahoraUtc,
                    Subtotal = subtotal,
                    Descuento = descuento,
                    Total = total,
                    Estado = EstadosVentaTurno.Pagada
                };
                _context.VentasTurno.Add(venta);
                await _context.SaveChangesAsync();

                foreach (var det in detalles)
                {
                    _context.VentasDetalle.Add(new VentaDetalle
                    {
                        IdVentaTurno = venta.IdVentaTurno,
                        IdServicio = det.Id_Servicio,
                        PrecioServicio = det.Servicio!.Precio
                    });
                }

                _auditoriaService.AgregarSinGuardar(
                    actor.IdUsuario,
                    "Finalizacion",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    $"Finalización de turno #{turno.Id_Turno} -> '{estadoFinal}'. Fin previsto: {previstaFin:yyyy-MM-dd HH:mm}; Fin real: {realFin:yyyy-MM-dd HH:mm}; Registro operador: {ahoraLocal:yyyy-MM-dd HH:mm:ss}; Insumos consumidos: {consumosPorTipo.Count}; Venta #{venta.IdVentaTurno} (Total: ${total:N2}).");

                _auditoriaService.AgregarSinGuardar(
                    actor.IdUsuario,
                    "Alta",
                    "VentaTurno",
                    ResultadosAuditoria.Exito,
                    $"Venta #{venta.IdVentaTurno} registrada para turno #{turno.Id_Turno} (Comprobante: {comprobante}, Subtotal: ${subtotal:N2}, Descuento: ${descuento:N2}, Seña: ${sena:N2}, Total: ${total:N2}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var detalleActualizado = await ObtenerTurnoPorIdAsync(turno.Id_Turno, actor, registrarAuditoria: false);
                return ServiceResult<TurnoDetalleVm>.Ok(
                    detalleActualizado!,
                    $"Turno #{turno.Id_Turno} registrado como '{estadoFinal}'.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<TurnoDetalleVm>.Fail("No se pudo registrar la finalización del turno. No se aplicaron descuentos ni cambios parciales.");
            }
        }

        // ------------------------------------------------------------------
        // UC-06: Consultar turnos, detalles, calendario y resumen MiPerfil
        // ------------------------------------------------------------------
        private TurnoItemVm MapearTurnoItem(
            Turno t,
            ActorTurnoContexto actor,
            DateTime ahoraLocal)
        {
            var detalles = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                .Select(d => new TurnoDetalleServicioVm
                {
                    IdServicio = d.Id_Servicio,
                    NombreServicio = d.Servicio?.Nombre ?? $"Servicio #{d.Id_Servicio}",
                    Precio = d.Servicio?.Precio ?? 0m,
                    Duracion = d.Servicio?.Duracion ?? 0,
                    IdPeluquero = d.Id_Peluquero,
                    NombrePeluquero = d.Peluquero?.Usuario != null
                        ? $"{d.Peluquero.Usuario.Nombre} {d.Peluquero.Usuario.Apellido}".Trim()
                        : $"Peluquero #{d.Id_Peluquero}"
                })
                .OrderBy(d => d.NombreServicio)
                .ToList();

            var peluquerosIds = detalles.Select(d => d.IdPeluquero).Distinct().ToList();
            var ventaActiva = t.Ventas?
                .OrderByDescending(v => v.IdVentaTurno)
                .FirstOrDefault(v => v.Estado != EstadosVentaTurno.Anulada);

            var subtotal = ventaActiva != null
                ? ventaActiva.Subtotal
                : Math.Round(detalles.Sum(d => d.Precio), 2, MidpointRounding.AwayFromZero);

            var descuento = ventaActiva != null ? ventaActiva.Descuento : 0m;
            var final = ventaActiva != null ? ventaActiva.Total : subtotal;

            var estadoNorm = EstadosTurno.Normalizar(t.Estado) ?? t.Estado;
            var esActivo = EstadosTurno.EsActivo(estadoNorm);
            var puedeGestionar = ActorPuedeGestionarTurno(actor, peluquerosIds) && ventaActiva == null;

            return new TurnoItemVm
            {
                IdTurno = t.Id_Turno,
                IdCliente = t.IdCliente,
                ClienteNombreCompleto = t.Cliente?.Usuario != null
                    ? $"{t.Cliente.Usuario.Nombre} {t.Cliente.Usuario.Apellido}".Trim()
                    : $"Cliente #{t.IdCliente}",
                ClienteDni = t.Cliente?.Usuario?.Dni,
                ClienteTelefono = t.Cliente?.Usuario?.Telefono,
                ClienteTieneCuentaWeb = !string.IsNullOrEmpty(t.Cliente?.Usuario?.PasswordHash),
                Fecha = t.Fecha,
                HoraInicio = t.Hora_Inicio,
                HoraFin = t.Hora_Fin,
                Estado = estadoNorm,
                SituacionTemporal = SituacionTemporalTurno.Calcular(estadoNorm, t.Fecha, t.Hora_Inicio, t.Hora_Fin, ahoraLocal),
                Observacion = t.Observacion,
                ImporteEstimado = subtotal,
                DescuentoEstimado = descuento,
                ImporteFinal = final,
                TieneVentaRegistrada = ventaActiva != null,
                Detalles = detalles,
                PeluquerosIds = peluquerosIds,
                PuedeVer = ActorPuedeVerTurno(actor, peluquerosIds),
                PuedeModificar = puedeGestionar && esActivo,
                PuedeCancelar = puedeGestionar && esActivo,
                PuedeRegistrar = puedeGestionar && esActivo,
                PuedeConfirmar = puedeGestionar && estadoNorm == EstadosTurno.Reservado,
                PuedeIniciar = puedeGestionar && (estadoNorm == EstadosTurno.Reservado || estadoNorm == EstadosTurno.Confirmado),
                PuedeMarcarAusente = puedeGestionar && (estadoNorm == EstadosTurno.Reservado || estadoNorm == EstadosTurno.Confirmado)
            };
        }

        public async Task<TurnoListadoVm> ConsultarTurnosAsync(
            TurnoFiltroDto filtro,
            ActorTurnoContexto actor,
            bool registrarAuditoria = false)
        {
            var pagina = filtro.Pagina < 1 ? 1 : filtro.Pagina;
            var tamPagina = filtro.CantidadPorPagina < 1 ? 15 : filtro.CantidadPorPagina;
            var estadoFiltro = string.IsNullOrWhiteSpace(filtro.Estado) ? "Todos" : filtro.Estado.Trim();

            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);

            var baseQuery = _context.Turnos
                .AsNoTracking()
                .Include(t => t.Cliente!)
                    .ThenInclude(c => c.Usuario)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .Include(t => t.Ventas)
                .AsQueryable();

            if (!actor.PuedeGestionarTodos && actor.IdPeluqueroPropio.HasValue)
            {
                var idPelPropio = actor.IdPeluqueroPropio.Value;
                baseQuery = baseQuery.Where(t => t.Detalles!.Any(d => d.Id_Peluquero == idPelPropio));
            }

            // KPIs del día para el alcance del actor
            var turnosHoyQuery = baseQuery.Where(t => t.Fecha == hoyLocal);
            var turnosHoyList = await turnosHoyQuery.Select(t => t.Estado).ToListAsync();
            var turnosHoyCount = turnosHoyList.Count;
            var activosHoyCount = turnosHoyList.Count(e => EstadosTurno.EsActivo(e));
            var enProcesoCount = turnosHoyList.Count(e => EstadosTurno.Normalizar(e) == EstadosTurno.EnProceso);
            var concluidosHoyCount = turnosHoyList.Count(e => EstadosTurno.EsFinalizado(e));

            var query = baseQuery;

            if (filtro.FechaDesde.HasValue)
                query = query.Where(t => t.Fecha >= filtro.FechaDesde.Value);

            if (filtro.FechaHasta.HasValue)
                query = query.Where(t => t.Fecha <= filtro.FechaHasta.Value);

            if (filtro.IdPeluquero.HasValue && filtro.IdPeluquero.Value > 0)
                query = query.Where(t => t.Detalles!.Any(d => d.Id_Peluquero == filtro.IdPeluquero.Value));

            if (filtro.IdCliente.HasValue && filtro.IdCliente.Value > 0)
                query = query.Where(t => t.IdCliente == filtro.IdCliente.Value);

            if (filtro.IdServicio.HasValue && filtro.IdServicio.Value > 0)
                query = query.Where(t => t.Detalles!.Any(d => d.Id_Servicio == filtro.IdServicio.Value));

            if (string.Equals(estadoFiltro, "Activos", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t =>
                    t.Estado == EstadosTurno.Reservado ||
                    t.Estado == EstadosTurno.Confirmado ||
                    t.Estado == EstadosTurno.EnProceso);
            }
            else if (!string.Equals(estadoFiltro, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                var estadoNorm = EstadosTurno.Normalizar(estadoFiltro) ?? estadoFiltro;
                query = query.Where(t => t.Estado == estadoNorm);
            }

            if (!string.IsNullOrWhiteSpace(filtro.ClienteSearch))
            {
                var term = NormalizarTexto(filtro.ClienteSearch).ToLowerInvariant();
                var termDni = ClienteService.NormalizarDni(filtro.ClienteSearch).ToLowerInvariant();
                var esId = int.TryParse(filtro.ClienteSearch.Trim(), out var idBuscado);
                query = query.Where(t =>
                    (esId && t.Id_Turno == idBuscado) ||
                    t.Cliente!.Usuario!.Nombre.ToLower().Contains(term) ||
                    t.Cliente.Usuario.Apellido.ToLower().Contains(term) ||
                    (t.Cliente.Usuario.Nombre + " " + t.Cliente.Usuario.Apellido).ToLower().Contains(term) ||
                    (t.Cliente.Usuario.Dni != null && (t.Cliente.Usuario.Dni.ToLower().Contains(term) || (!string.IsNullOrEmpty(termDni) && t.Cliente.Usuario.Dni.ToLower().Contains(termDni)))) ||
                    (t.Cliente.Usuario.Telefono != null && t.Cliente.Usuario.Telefono.ToLower().Contains(term)));
            }

            var totalCount = await query.CountAsync();
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)tamPagina);
            if (pagina > totalPages) pagina = totalPages;

            var entidadTurnos = await query
                .OrderByDescending(t => t.Fecha)
                .ThenBy(t => t.Hora_Inicio)
                .ThenByDescending(t => t.Id_Turno)
                .Skip((pagina - 1) * tamPagina)
                .Take(tamPagina)
                .ToListAsync();

            var items = entidadTurnos.Select(t => MapearTurnoItem(t, actor, ahoraLocal)).ToList();

            var peluquerosFiltro = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Where(p => p.Usuario != null && (actor.PuedeGestionarTodos || p.Id == actor.IdPeluqueroPropio))
                .OrderBy(p => p.Usuario!.Nombre)
                .ThenBy(p => p.Usuario!.Apellido)
                .Select(p => new PeluqueroDisponibleResumenVm
                {
                    IdPeluquero = p.Id,
                    IdUsuario = p.IdUsuario,
                    NombreCompleto = (p.Usuario!.Nombre + " " + p.Usuario.Apellido).Trim(),
                    FotoPerfil = p.Usuario.FotoPerfil
                })
                .ToListAsync();

            var serviciosFiltro = await _context.Servicios
                .AsNoTracking()
                .OrderBy(s => s.Nombre)
                .Select(s => new ServicioSelectorItemVm
                {
                    IdServicio = s.Id_servicio,
                    Nombre = s.Nombre,
                    Precio = s.Precio,
                    Duracion = s.Duracion
                })
                .ToListAsync();

            if (registrarAuditoria)
            {
                await _auditoriaService.RegistrarAsync(
                    actor.IdUsuario,
                    "Consulta",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    $"Consulta de turnos (Resultados: {totalCount}, Estado: {estadoFiltro}, FechaDesde: {filtro.FechaDesde?.ToString("yyyy-MM-dd") ?? "-"}, FechaHasta: {filtro.FechaHasta?.ToString("yyyy-MM-dd") ?? "-"}).");
            }

            return new TurnoListadoVm
            {
                Items = items,
                Filtro = new TurnoFiltroDto
                {
                    FechaDesde = filtro.FechaDesde,
                    FechaHasta = filtro.FechaHasta,
                    IdPeluquero = filtro.IdPeluquero,
                    IdCliente = filtro.IdCliente,
                    ClienteSearch = filtro.ClienteSearch,
                    IdServicio = filtro.IdServicio,
                    Estado = estadoFiltro,
                    Pagina = pagina,
                    CantidadPorPagina = tamPagina
                },
                TotalCount = totalCount,
                TotalPages = totalPages,
                TurnosHoyCount = turnosHoyCount,
                ActivosHoyCount = activosHoyCount,
                EnProcesoCount = enProcesoCount,
                ConcluidosHoyCount = concluidosHoyCount,
                PeluquerosFiltro = peluquerosFiltro,
                ServiciosFiltro = serviciosFiltro,
                Actor = actor
            };
        }

        public async Task<TurnoDetalleVm?> ObtenerTurnoPorIdAsync(
            int idTurno,
            ActorTurnoContexto actor,
            bool registrarAuditoria = false)
        {
            if (idTurno <= 0)
                return null;

            var turno = await _context.Turnos
                .AsNoTracking()
                .Include(t => t.Cliente!)
                    .ThenInclude(c => c.Usuario)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .Include(t => t.ClientePromociones!)
                    .ThenInclude(cp => cp.Promocion)
                .Include(t => t.Ventas!)
                    .ThenInclude(v => v.Detalles!)
                        .ThenInclude(vd => vd.Servicio)
                .FirstOrDefaultAsync(t => t.Id_Turno == idTurno);

            if (turno == null)
                return null;

            var peluquerosIds = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                .Select(d => d.Id_Peluquero)
                .Distinct()
                .ToList();

            if (!ActorPuedeVerTurno(actor, peluquerosIds))
            {
                await _auditoriaService.RegistrarAsync(
                    actor.IdUsuario,
                    "AccesoDenegado",
                    "Turno",
                    ResultadosAuditoria.Error,
                    $"Intento no autorizado de acceder al detalle del turno #{idTurno} por usuario #{actor.IdUsuario}.");
                return null;
            }

            var ahoraLocal = AhoraSalonLocal();
            var itemVm = MapearTurnoItem(turno, actor, ahoraLocal);
            var idsServicios = itemVm.Detalles.Select(d => d.IdServicio).Distinct().ToList();
            var asignaciones = itemVm.Detalles.Select(d => new AsignacionServicioPeluqueroDto
            {
                IdServicio = d.IdServicio,
                IdPeluquero = d.IdPeluquero
            }).ToList();

            var (insumos, _, _) = await ObtenerInsumosRequeridosParaServiciosAsync(idsServicios, turno.Fecha);
            var (_, _, equipamientos) = await ValidarDisponibilidadEquipamientoAsync(
                turno.Fecha,
                turno.Hora_Inicio,
                turno.Hora_Fin,
                asignaciones,
                idTurnoExcluir: turno.Id_Turno);

            var cpAsociada = (turno.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                .OrderByDescending(cp => cp.IdClientePromocion)
                .FirstOrDefault();

            var promosEval = await _promocionService.ObtenerPromocionesAplicablesAsync(
                turno.Fecha,
                idsServicios,
                turno.IdCliente);

            var venta = turno.Ventas?
                .OrderByDescending(v => v.IdVentaTurno)
                .FirstOrDefault(v => v.Estado != EstadosVentaTurno.Anulada);

            VentaTurnoResumenVm? ventaVm = null;
            if (venta != null)
            {
                ventaVm = new VentaTurnoResumenVm
                {
                    IdVentaTurno = venta.IdVentaTurno,
                    Comprobante = venta.Comprobante,
                    Sena = venta.Seña,
                    FechaHoraUtc = venta.FechaHora,
                    FechaHoraLocal = AgendaPeluqueroService.ConvertirUtcASalonLocal(venta.FechaHora),
                    Subtotal = venta.Subtotal,
                    Descuento = venta.Descuento,
                    Total = venta.Total,
                    Estado = venta.Estado,
                    Detalles = (venta.Detalles ?? Enumerable.Empty<VentaDetalle>())
                        .Select(vd => new VentaDetalleItemVm
                        {
                            IdVentaDetalle = vd.IdVentaDetalle,
                            IdServicio = vd.IdServicio,
                            NombreServicio = vd.Servicio?.Nombre ?? $"Servicio #{vd.IdServicio}",
                            PrecioServicio = vd.PrecioServicio
                        })
                        .ToList()
                };
            }

            if (registrarAuditoria)
            {
                await _auditoriaService.RegistrarAsync(
                    actor.IdUsuario,
                    "Consulta",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    $"Consulta de detalle del turno #{turno.Id_Turno}.");
            }

            return new TurnoDetalleVm
            {
                Turno = itemVm,
                DuracionTotalMinutos = itemVm.Detalles.Sum(d => d.Duracion),
                CantidadPersonasAdmitida = 1,
                ClienteEmail = turno.Cliente?.Usuario?.Email,
                InsumosRequeridos = insumos,
                EquipamientosRequeridos = equipamientos,
                PromocionAsociadaId = cpAsociada?.IdPromocion,
                PromocionAsociadaNombre = cpAsociada?.Promocion?.Nombre,
                PromocionesElegibles = promosEval.PromocionesAplicables,
                Venta = ventaVm,
                LimitacionesModelo =
                [
                    "El modelo vigente admite 1 persona por turno (PK compuesta de TurnoDetalles por peluquero, turno y servicio).",
                    "Las promociones generales sin registro en ClientePromocion se evalúan dinámicamente por fecha y combo, y su descuento se consolida en VentaTurno al finalizar."
                ]
            };
        }

        public async Task<TurnoFormularioPaginaVm?> PrepararFormularioCrearAsync(
            ActorTurnoContexto actor,
            bool esEspontaneo,
            DateOnly? fechaInicial = null,
            int? idPeluqueroInicial = null,
            int? idClienteInicial = null)
        {
            var hoy = HoySalonLocal();
            var ahora = AhoraSalonLocal();
            var fecha = esEspontaneo ? hoy : (fechaInicial.HasValue && fechaInicial.Value >= hoy ? fechaInicial.Value : hoy);

            var servicios = await BuscarServiciosActivosAsync();
            var peluqueros = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Where(p => p.Usuario != null &&
                            p.Usuario.Estado == EstadosRegistro.Activo &&
                            (actor.PuedeGestionarTodos || p.Id == actor.IdPeluqueroPropio))
                .OrderBy(p => p.Usuario!.Nombre)
                .ThenBy(p => p.Usuario!.Apellido)
                .Select(p => new PeluqueroDisponibleResumenVm
                {
                    IdPeluquero = p.Id,
                    IdUsuario = p.IdUsuario,
                    NombreCompleto = (p.Usuario!.Nombre + " " + p.Usuario.Apellido).Trim(),
                    FotoPerfil = p.Usuario.FotoPerfil,
                    TieneAgendaVigente = p.Agendas!.Any(a =>
                        a.Estado == EstadosRegistro.Activo &&
                        a.FechaDesde <= fecha &&
                        (a.FechaHasta == null || a.FechaHasta >= fecha) &&
                        a.HorariosSemanales!.Any())
                })
                .ToListAsync();

            var clientesIniciales = await BuscarClientesAsync(null, 15);
            var advertencias = new List<string>();
            if (servicios.Count == 0)
                advertencias.Add("No existen servicios activos registrados en el sistema.");
            if (peluqueros.Count == 0)
                advertencias.Add("No existen peluqueros activos disponibles para asignar.");

            var horaIni = esEspontaneo
                ? new TimeOnly(ahora.Hour, (ahora.Minute / 15) * 15)
                : new TimeOnly(9, 0);

            var inputCrear = new TurnoCrearDto
            {
                EsAtencionEspontanea = esEspontaneo,
                CantidadPersonas = 1,
                Fecha = fecha,
                HoraInicio = horaIni
            };

            if (idClienteInicial.HasValue && idClienteInicial.Value > 0)
            {
                var cliPre = await _clienteService.ObtenerPorIdAsync(idClienteInicial.Value);
                if (cliPre?.Usuario != null)
                {
                    if (string.Equals(cliPre.Usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                    {
                        inputCrear.IdClienteExistente = cliPre.Id;
                        inputCrear.ClienteNombre = cliPre.Usuario.Nombre;
                        inputCrear.ClienteApellido = cliPre.Usuario.Apellido;
                        inputCrear.ClienteTelefono = cliPre.Usuario.Telefono;
                        inputCrear.ClienteDni = cliPre.Usuario.Dni;

                        if (!clientesIniciales.Any(c => c.IdCliente == cliPre.Id))
                        {
                            clientesIniciales.Insert(0, new ClienteBusquedaItemVm
                            {
                                IdCliente = cliPre.Id,
                                NombreCompleto = $"{cliPre.Usuario.Nombre} {cliPre.Usuario.Apellido}".Trim(),
                                Dni = cliPre.Usuario.Dni,
                                Telefono = cliPre.Usuario.Telefono,
                                TieneCuentaWeb = !string.IsNullOrEmpty(cliPre.Usuario.PasswordHash)
                            });
                        }
                    }
                    else
                    {
                        advertencias.Add("El cliente seleccionado se encuentra inactivo y no puede recibir nuevos turnos hasta ser reactivado.");
                    }
                }
            }

            if (!actor.PuedeGestionarTodos && actor.IdPeluqueroPropio.HasValue)
            {
                idPeluqueroInicial = actor.IdPeluqueroPropio.Value;
            }

            if (idPeluqueroInicial.HasValue && idPeluqueroInicial.Value > 0 && servicios.Count > 0)
            {
                var primerServicioHabilitado = await _context.PeluqueroServicios
                    .AsNoTracking()
                    .Where(ps => ps.PeluqueroId == idPeluqueroInicial.Value &&
                                 ps.Servicio != null &&
                                 ps.Servicio.Estado == EstadosRegistro.Activo)
                    .Select(ps => (int?)ps.ServicioId)
                    .FirstOrDefaultAsync();

                if (primerServicioHabilitado.HasValue)
                {
                    inputCrear.Asignaciones.Add(new AsignacionServicioPeluqueroDto
                    {
                        IdServicio = primerServicioHabilitado.Value,
                        IdPeluquero = idPeluqueroInicial.Value
                    });
                }
            }

            var catalogoInicial = await ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = inputCrear.Fecha,
                HoraInicio = esEspontaneo ? inputCrear.HoraInicio : null,
                HoraFinManual = inputCrear.HoraFinManual,
                EsAtencionEspontanea = esEspontaneo,
                AsignacionesSeleccionadas = inputCrear.Asignaciones
            }, actor);

            return new TurnoFormularioPaginaVm
            {
                EsEdicion = false,
                EsAtencionEspontanea = esEspontaneo,
                TieneHoraInicioDefinida = esEspontaneo,
                InputCrear = inputCrear,
                ServiciosActivos = servicios,
                PeluquerosActivos = peluqueros,
                ClientesIniciales = clientesIniciales,
                CatalogoInicial = catalogoInicial,
                Actor = actor,
                Advertencias = advertencias
            };
        }

        public async Task<TurnoFormularioPaginaVm?> PrepararFormularioEditarAsync(
            int idTurno,
            ActorTurnoContexto actor)
        {
            var detalle = await ObtenerTurnoPorIdAsync(idTurno, actor, registrarAuditoria: false);
            if (detalle == null || !detalle.Turno.PuedeModificar)
                return null;

            var servicios = await BuscarServiciosActivosAsync();
            var peluqueros = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Where(p => p.Usuario != null &&
                            p.Usuario.Estado == EstadosRegistro.Activo &&
                            (actor.PuedeGestionarTodos || p.Id == actor.IdPeluqueroPropio))
                .OrderBy(p => p.Usuario!.Nombre)
                .ThenBy(p => p.Usuario!.Apellido)
                .Select(p => new PeluqueroDisponibleResumenVm
                {
                    IdPeluquero = p.Id,
                    IdUsuario = p.IdUsuario,
                    NombreCompleto = (p.Usuario!.Nombre + " " + p.Usuario.Apellido).Trim(),
                    FotoPerfil = p.Usuario.FotoPerfil,
                    TieneAgendaVigente = p.Agendas!.Any(a =>
                        a.Estado == EstadosRegistro.Activo &&
                        a.FechaDesde <= detalle.Turno.Fecha &&
                        (a.FechaHasta == null || a.FechaHasta >= detalle.Turno.Fecha) &&
                        a.HorariosSemanales!.Any())
                })
                .ToListAsync();

            var asignaciones = detalle.Turno.Detalles.Select(d => new AsignacionServicioPeluqueroDto
            {
                IdServicio = d.IdServicio,
                IdPeluquero = d.IdPeluquero
            }).ToList();

            var inputEditar = new TurnoEditarDto
            {
                IdTurno = detalle.Turno.IdTurno,
                CantidadPersonas = 1,
                IdClienteExistente = detalle.Turno.IdCliente,
                ClienteNombre = string.Empty,
                ClienteApellido = string.Empty,
                ClienteTelefono = detalle.Turno.ClienteTelefono,
                ClienteDni = detalle.Turno.ClienteDni,
                Fecha = detalle.Turno.Fecha,
                HoraInicio = detalle.Turno.HoraInicio,
                HoraFinManual = detalle.Turno.HoraFin,
                Observacion = detalle.Turno.Observacion,
                IdPromocionSeleccionada = detalle.PromocionAsociadaId,
                Asignaciones = asignaciones
            };

            var cli = await _clienteService.ObtenerPorIdAsync(detalle.Turno.IdCliente);
            if (cli?.Usuario != null)
            {
                inputEditar.ClienteNombre = cli.Usuario.Nombre;
                inputEditar.ClienteApellido = cli.Usuario.Apellido;
                inputEditar.ClienteTelefono = cli.Usuario.Telefono;
                inputEditar.ClienteDni = cli.Usuario.Dni;
            }

            var sim = await SimularReservaAsync(new TurnoSimulacionRequestDto
            {
                IdTurnoExcluir = detalle.Turno.IdTurno,
                Fecha = inputEditar.Fecha,
                HoraInicio = inputEditar.HoraInicio,
                HoraFinManual = inputEditar.HoraFinManual,
                IdClienteExistente = inputEditar.IdClienteExistente,
                IdPromocionSeleccionada = inputEditar.IdPromocionSeleccionada,
                Asignaciones = asignaciones
            }, actor);

            var catalogoInicial = await ConsultarDisponibilidadServiciosAsync(new ServicioDisponibilidadRequestDto
            {
                Fecha = inputEditar.Fecha,
                HoraInicio = inputEditar.HoraInicio,
                HoraFinManual = inputEditar.HoraFinManual,
                IdTurnoExcluir = detalle.Turno.IdTurno,
                AsignacionesSeleccionadas = asignaciones
            }, actor);

            return new TurnoFormularioPaginaVm
            {
                EsEdicion = true,
                EsAtencionEspontanea = false,
                TieneHoraInicioDefinida = true,
                IdTurnoEditar = detalle.Turno.IdTurno,
                EstadoActual = detalle.Turno.Estado,
                InputEditar = inputEditar,
                ServiciosActivos = servicios,
                PeluquerosActivos = peluqueros,
                ClientesIniciales = await BuscarClientesAsync(null, 15),
                CatalogoInicial = catalogoInicial,
                SimulacionInicial = sim,
                Actor = actor
            };
        }

        public async Task<TurnoRegistrarPaginaVm?> PrepararPaginaRegistrarAsync(
            int idTurno,
            ActorTurnoContexto actor)
        {
            var detalle = await ObtenerTurnoPorIdAsync(idTurno, actor, registrarAuditoria: false);
            if (detalle == null || !detalle.Turno.PuedeRegistrar)
                return null;

            var ahoraLocal = AhoraSalonLocal();
            var idsServicios = detalle.Turno.Detalles.Select(d => d.IdServicio).Distinct().ToList();
            var promos = await _promocionService.ObtenerPromocionesAplicablesAsync(
                detalle.Turno.Fecha,
                idsServicios,
                detalle.Turno.IdCliente);

            var promoPorDefecto = detalle.PromocionAsociadaId
                ?? promos.PromocionesAplicables.FirstOrDefault()?.IdPromocion;

            var insumosCero = detalle.InsumosRequeridos
                .Where(i => i.SinRecetaDefinida)
                .Select(i => i.NombreTipoInsumo)
                .ToList();

            return new TurnoRegistrarPaginaVm
            {
                Detalle = detalle,
                StockSuficienteTodosInsumos = detalle.InsumosRequeridos.All(i => i.StockSuficiente),
                InsumosConRecetaCero = insumosCero,
                PromocionesAplicables = promos,
                Input = new TurnoRegistrarFinalizacionDto
                {
                    IdTurno = detalle.Turno.IdTurno,
                    FechaFinReal = DateOnly.FromDateTime(ahoraLocal),
                    HoraFinReal = new TimeOnly(ahoraLocal.Hour, ahoraLocal.Minute),
                    IdPromocionAplicar = promoPorDefecto,
                    Sena = 0m
                }
            };
        }

        public async Task<TurnoCalendarioVm> ObtenerCalendarioAsync(
            DateOnly? fechaReferencia,
            string? vistaRaw,
            int? idPeluqueroFiltro,
            ActorTurnoContexto actor)
        {
            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var fechaRef = fechaReferencia.HasValue && fechaReferencia.Value != default ? fechaReferencia.Value : hoyLocal;
            var vista = string.Equals(vistaRaw, "dia", StringComparison.OrdinalIgnoreCase) ? "dia" : "semana";

            DateOnly inicioRango;
            DateOnly finRango;
            if (vista == "dia")
            {
                inicioRango = fechaRef;
                finRango = fechaRef;
            }
            else
            {
                var offsetLunes = DiasSemanaIso.DesdeDayOfWeek(fechaRef.DayOfWeek) - 1;
                inicioRango = fechaRef.AddDays(-offsetLunes);
                finRango = inicioRango.AddDays(6);
            }

            if (!actor.PuedeGestionarTodos && actor.IdPeluqueroPropio.HasValue)
                idPeluqueroFiltro = actor.IdPeluqueroPropio.Value;

            var peluquerosDisponibles = await _context.Peluqueros
                .AsNoTracking()
                .Include(p => p.Usuario)
                .Where(p => p.Usuario != null &&
                            p.Usuario.Estado == EstadosRegistro.Activo &&
                            (actor.PuedeGestionarTodos || p.Id == actor.IdPeluqueroPropio))
                .OrderBy(p => p.Usuario!.Nombre)
                .ThenBy(p => p.Usuario!.Apellido)
                .Select(p => new PeluqueroDisponibleResumenVm
                {
                    IdPeluquero = p.Id,
                    IdUsuario = p.IdUsuario,
                    NombreCompleto = (p.Usuario!.Nombre + " " + p.Usuario.Apellido).Trim(),
                    FotoPerfil = p.Usuario.FotoPerfil
                })
                .ToListAsync();

            var peluquerosMostrar = idPeluqueroFiltro.HasValue && idPeluqueroFiltro.Value > 0
                ? peluquerosDisponibles.Where(p => p.IdPeluquero == idPeluqueroFiltro.Value).ToList()
                : peluquerosDisponibles;

            var idsPelMostrar = peluquerosMostrar.Select(p => p.IdPeluquero).ToList();

            var agendas = await _context.AgendasPeluquero
                .AsNoTracking()
                .Include(a => a.HorariosSemanales)
                .Include(a => a.Excepciones)
                .Where(a => idsPelMostrar.Contains(a.IdPeluquero) &&
                            a.Estado == EstadosRegistro.Activo &&
                            a.FechaDesde <= finRango &&
                            (a.FechaHasta == null || a.FechaHasta >= inicioRango))
                .ToListAsync();

            var turnos = await _context.Turnos
                .AsNoTracking()
                .Include(t => t.Cliente!)
                    .ThenInclude(c => c.Usuario)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .Include(t => t.Ventas)
                .Where(t => t.Fecha >= inicioRango &&
                            t.Fecha <= finRango &&
                            t.Detalles!.Any(d => idsPelMostrar.Contains(d.Id_Peluquero)))
                .OrderBy(t => t.Hora_Inicio)
                .ToListAsync();

            var turnosVm = turnos.Select(t => MapearTurnoItem(t, actor, ahoraLocal)).ToList();

            var dias = new List<CalendarioDiaVm>();
            for (var d = inicioRango; d <= finRango; d = d.AddDays(1))
            {
                var diaIso = DiasSemanaIso.DesdeDayOfWeek(d.DayOfWeek);
                var inicioDiaUtc = AgendaPeluqueroService.CombinarSalonLocalAUtc(d, TimeOnly.MinValue);
                var finDiaUtc = AgendaPeluqueroService.CombinarSalonLocalAUtc(d.AddDays(1), TimeOnly.MinValue);

                var cols = new List<CalendarioPeluqueroDiaVm>();
                foreach (var pel in peluquerosMostrar)
                {
                    var agendasDia = agendas
                        .Where(a => a.IdPeluquero == pel.IdPeluquero &&
                                    a.FechaDesde <= d &&
                                    (a.FechaHasta == null || a.FechaHasta >= d))
                        .ToList();

                    var franjas = agendasDia
                        .SelectMany(a => a.HorariosSemanales ?? Enumerable.Empty<HorarioSemanalDetalle>())
                        .Where(h => h.DiaSemana == diaIso)
                        .OrderBy(h => h.HoraInicio)
                        .Select(h => new CalendarioFranjaLaboralVm
                        {
                            HoraInicio = h.HoraInicio,
                            HoraFin = h.HoraFin,
                            TipoTurno = h.TipoTurno
                        })
                        .ToList();

                    var excepciones = agendasDia
                        .SelectMany(a => a.Excepciones ?? Enumerable.Empty<ExcepcionHorario>())
                        .Where(e => e.FechaDesde < finDiaUtc && inicioDiaUtc < e.FechaHasta)
                        .Select(e =>
                        {
                            var locIni = AgendaPeluqueroService.ConvertirUtcASalonLocal(e.FechaDesde);
                            var locFin = AgendaPeluqueroService.ConvertirUtcASalonLocal(e.FechaHasta);
                            var hIni = DateOnly.FromDateTime(locIni) < d ? TimeOnly.MinValue : TimeOnly.FromDateTime(locIni);
                            var hFin = DateOnly.FromDateTime(locFin) > d || locFin.Date > d.ToDateTime(TimeOnly.MinValue).Date
                                ? new TimeOnly(23, 59)
                                : TimeOnly.FromDateTime(locFin);
                            return new CalendarioExcepcionVm
                            {
                                IdExcepcion = e.IdExcepcion,
                                HoraInicio = hIni,
                                HoraFin = hFin,
                                Motivo = e.Motivo
                            };
                        })
                        .OrderBy(e => e.HoraInicio)
                        .ToList();

                    var turnosDiaPel = turnosVm
                        .Where(t => t.Fecha == d && t.PeluquerosIds.Contains(pel.IdPeluquero))
                        .ToList();

                    cols.Add(new CalendarioPeluqueroDiaVm
                    {
                        IdPeluquero = pel.IdPeluquero,
                        NombrePeluquero = pel.NombreCompleto,
                        TieneAgendaVigente = agendasDia.Count > 0,
                        FranjasLaborales = franjas,
                        Excepciones = excepciones,
                        Turnos = turnosDiaPel
                    });
                }

                dias.Add(new CalendarioDiaVm
                {
                    Fecha = d,
                    DiaNombre = DiasSemanaIso.Nombre(diaIso),
                    EsHoy = d == hoyLocal,
                    Peluqueros = cols
                });
            }

            return new TurnoCalendarioVm
            {
                FechaReferencia = fechaRef,
                FechaInicioRango = inicioRango,
                FechaFinRango = finRango,
                Vista = vista,
                IdPeluqueroSeleccionado = idPeluqueroFiltro,
                PeluquerosDisponibles = peluquerosDisponibles,
                Dias = dias,
                Actor = actor
            };
        }

        public async Task<(List<TurnoItemVm> TurnosHoy, List<TurnoItemVm> ProximosTurnos, List<TurnoItemVm> HistorialConcluidos)>
            ObtenerResumenTurnosPeluqueroAsync(int idPeluquero, ActorTurnoContexto actor)
        {
            if (idPeluquero <= 0)
                return (new(), new(), new());

            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);

            var turnos = await _context.Turnos
                .AsNoTracking()
                .Include(t => t.Cliente!)
                    .ThenInclude(c => c.Usuario)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .Include(t => t.Ventas)
                .Where(t => t.Detalles!.Any(d => d.Id_Peluquero == idPeluquero))
                .ToListAsync();

            var items = turnos.Select(t => MapearTurnoItem(t, actor, ahoraLocal)).ToList();

            var hoy = items
                .Where(t => t.Fecha == hoyLocal)
                .OrderBy(t => t.HoraInicio)
                .ToList();

            var proximos = items
                .Where(t => t.Fecha > hoyLocal && EstadosTurno.EsActivo(t.Estado))
                .OrderBy(t => t.Fecha)
                .ThenBy(t => t.HoraInicio)
                .Take(15)
                .ToList();

            var historial = items
                .Where(t => EstadosTurno.EsFinalizado(t.Estado))
                .OrderByDescending(t => t.Fecha)
                .ThenByDescending(t => t.HoraInicio)
                .Take(15)
                .ToList();

            return (hoy, proximos, historial);
        }

        // ------------------------------------------------------------------
        // Portal de Autogestión de Clientes (UC-15..UC-18, UC-22..UC-23)
        // Reutiliza reglas de TurnoService garantizando titularidad estricta
        // y ocultando detalles internos de inventario/terceros.
        // ------------------------------------------------------------------

        private static string SanitizarMotivoPeluqueroCliente(string? motivo)
        {
            if (string.IsNullOrWhiteSpace(motivo))
                return "Profesional no disponible en el horario elegido.";

            if (motivo.Contains("Sin agenda", StringComparison.OrdinalIgnoreCase) ||
                motivo.Contains("horario laboral", StringComparison.OrdinalIgnoreCase))
            {
                return "El profesional no atiende en esa fecha u horario.";
            }

            if (motivo.Contains("excepci", StringComparison.OrdinalIgnoreCase) ||
                motivo.Contains("ausenc", StringComparison.OrdinalIgnoreCase) ||
                motivo.Contains("bloqueo", StringComparison.OrdinalIgnoreCase))
            {
                return "El profesional no se encuentra disponible en esa fecha u horario.";
            }

            if (motivo.Contains("supera las 23:59", StringComparison.OrdinalIgnoreCase))
                return "La duración supera el horario de cierre del día.";

            return "El profesional ya posee otro compromiso en esa franja horaria.";
        }

        private static string SanitizarMensajeDisponibilidadCliente(string msg)
        {
            if (msg.Contains("vigente:", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("vencido", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("stock", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("insumo", StringComparison.OrdinalIgnoreCase))
            {
                return "Insumos no disponibles para realizar los servicios seleccionados en esa fecha.";
            }

            if (msg.Contains("equipamiento", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("equipo", StringComparison.OrdinalIgnoreCase))
            {
                return "El equipamiento requerido no está disponible en esa franja horaria.";
            }

            if (msg.Contains("El peluquero ya tiene", StringComparison.OrdinalIgnoreCase) ||
                msg.Contains("peluquero", StringComparison.OrdinalIgnoreCase) && msg.Contains("turno", StringComparison.OrdinalIgnoreCase))
            {
                return "El profesional ya posee otro compromiso en esa franja horaria.";
            }

            return msg;
        }

        private static string ConstruirAuditoriaTurnoClienteJson(
            int idTurno,
            int idCliente,
            DateOnly fecha,
            TimeOnly horaInicio,
            TimeOnly horaFin,
            int cantidadServicios,
            decimal subtotal,
            decimal descuento,
            decimal totalEstimado,
            ResultadoEvaluacionPromocionVm? promoEval,
            string? observacion = null)
        {
            var payload = new
            {
                referencia = $"Turno #{idTurno}",
                origen = "AutogestionCliente",
                idTurno,
                idCliente,
                fecha = fecha.ToString("yyyy-MM-dd"),
                horaInicio = horaInicio.ToString("HH:mm"),
                horaFin = horaFin.ToString("HH:mm"),
                cantidadServicios,
                subtotal,
                descuento,
                totalEstimado,
                idPromocion = promoEval?.IdPromocion,
                nombrePromocion = promoEval?.NombrePromocion,
                observacion
            };

            return JsonSerializer.Serialize(payload);
        }

        private async Task<Turno?> BuscarSolapamientoActivoClienteAsync(
            int idCliente,
            DateOnly fecha,
            TimeOnly horaInicio,
            TimeOnly horaFin,
            int? idTurnoExcluir = null)
        {
            return await _context.Turnos
                .AsNoTracking()
                .Where(t => t.IdCliente == idCliente &&
                            t.Fecha == fecha &&
                            (!idTurnoExcluir.HasValue || t.Id_Turno != idTurnoExcluir.Value) &&
                            (t.Estado == EstadosTurno.Reservado ||
                             t.Estado == EstadosTurno.Confirmado ||
                             t.Estado == EstadosTurno.EnProceso) &&
                            t.Hora_Inicio < horaFin &&
                            t.Hora_Fin > horaInicio)
                .OrderBy(t => t.Hora_Inicio)
                .FirstOrDefaultAsync();
        }

        public async Task<CatalogoServiciosDisponibilidadVm> ConsultarCatalogoServiciosClienteAsync(
            ServicioDisponibilidadRequestDto dto)
        {
            var req = new ServicioDisponibilidadRequestDto
            {
                Fecha = dto.Fecha,
                HoraInicio = dto.HoraInicio,
                HoraFinManual = null,
                IdTurnoExcluir = dto.IdTurnoExcluir,
                EsAtencionEspontanea = false,
                AsignacionesSeleccionadas = dto.AsignacionesSeleccionadas ?? new List<AsignacionServicioPeluqueroDto>()
            };

            var catalogo = await ConsultarDisponibilidadServiciosAsync(req, actor: null);

            foreach (var srv in catalogo.Servicios)
            {
                srv.TieneLotesVencidosRelevantes = false;
                srv.EsEstimacionFuturaInsumos = false;

                var motivosSanitizados = new List<string>();
                if (!srv.InsumosOk)
                    motivosSanitizados.Add("no hay insumos disponibles para la fecha elegida");
                if (!srv.PeluquerosHabilitadosOk)
                    motivosSanitizados.Add("no hay profesionales habilitados para este servicio");
                if (srv.HorarioPeluqueroOk == false)
                {
                    var motivoCierre = srv.MotivosIndisponibilidad.FirstOrDefault(m => m.Contains("23:59", StringComparison.OrdinalIgnoreCase));
                    motivosSanitizados.Add(motivoCierre ?? "no hay profesionales disponibles en el horario seleccionado");
                }
                if (!srv.EquipamientoOk)
                    motivosSanitizados.Add("el equipamiento necesario no está disponible en ese horario");

                srv.MotivosIndisponibilidad = motivosSanitizados.Distinct().ToList();
                srv.MensajeIndisponibilidad = srv.MotivosIndisponibilidad.Count > 0
                    ? $"No disponible: {string.Join("; ", srv.MotivosIndisponibilidad)}."
                    : string.Empty;

                foreach (var pel in srv.Peluqueros)
                {
                    if (!pel.DisponibleEnHorario)
                        pel.MotivoNoDisponible = SanitizarMotivoPeluqueroCliente(pel.MotivoNoDisponible);
                }
            }

            return catalogo;
        }

        public async Task<List<HorarioDisponibleSlotVm>> ObtenerHorariosDisponiblesClienteAsync(
            DateOnly fecha,
            IReadOnlyCollection<AsignacionServicioPeluqueroDto> asignaciones,
            int idCliente,
            int? idTurnoExcluir = null)
        {
            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            if (fecha == default || fecha < hoyLocal)
                return new List<HorarioDisponibleSlotVm>();

            var validAsig = (asignaciones ?? Array.Empty<AsignacionServicioPeluqueroDto>())
                .Where(a => a.IdServicio > 0 && a.IdPeluquero > 0)
                .ToList();

            if (validAsig.Count == 0 || validAsig.Select(a => a.IdServicio).Distinct().Count() != validAsig.Count)
                return new List<HorarioDisponibleSlotVm>();

            var idsServicios = validAsig.Select(a => a.IdServicio).Distinct().ToList();
            var (_, confInsumos, _) = await ObtenerInsumosRequeridosParaServiciosAsync(idsServicios, fecha);
            if (confInsumos.Count > 0)
                return new List<HorarioDisponibleSlotVm>();

            var slots = await ObtenerHorariosDisponiblesAsync(
                fecha,
                validAsig,
                idTurnoExcluir,
                esEspontaneo: false,
                pasoMinutos: 15);

            if (slots.Count == 0)
                return slots;

            var intervalosCliente = idCliente > 0
                ? await _context.Turnos
                    .AsNoTracking()
                    .Where(t => t.IdCliente == idCliente &&
                                t.Fecha == fecha &&
                                (!idTurnoExcluir.HasValue || t.Id_Turno != idTurnoExcluir.Value) &&
                                (t.Estado == EstadosTurno.Reservado ||
                                 t.Estado == EstadosTurno.Confirmado ||
                                 t.Estado == EstadosTurno.EnProceso))
                    .Select(t => new { t.Hora_Inicio, t.Hora_Fin })
                    .ToListAsync()
                : new();

            var horaActual = TimeOnly.FromDateTime(ahoraLocal);

            return slots
                .Where(s =>
                    (fecha > hoyLocal || s.HoraInicio > horaActual) &&
                    !intervalosCliente.Any(i => i.Hora_Inicio < s.HoraFin && i.Hora_Fin > s.HoraInicio))
                .ToList();
        }

        private async Task ReevaluarPromocionesReservadasEnEdicionAsync(
            TurnoSimulacionResultadoVm resultado,
            int idTurno,
            int idCliente,
            DateOnly fecha,
            IReadOnlyCollection<int> idsServicios,
            int? idPromocionSeleccionada)
        {
            if (resultado.EvaluacionPromociones == null || idsServicios.Count == 0)
                return;

            var reservadasTurno = await _context.ClientePromociones
                .AsNoTracking()
                .Include(cp => cp.Promocion!)
                    .ThenInclude(p => p.PromoServicios)
                .Where(cp => cp.IdTurno == idTurno &&
                             cp.IdCliente == idCliente &&
                             cp.Estado == EstadosClientePromocion.Reservada &&
                             cp.Promocion != null &&
                             cp.Promocion.Estado == EstadosRegistro.Activo)
                .ToListAsync();

            if (reservadasTurno.Count == 0)
                return;

            var serviciosDto = await _context.Servicios
                .AsNoTracking()
                .Where(s => idsServicios.Contains(s.Id_servicio) && s.Estado == EstadosRegistro.Activo)
                .Select(s => new ServicioSolicitadoDto
                {
                    IdServicio = s.Id_servicio,
                    Nombre = s.Nombre,
                    Precio = s.Precio
                })
                .ToListAsync();

            if (serviciosDto.Count == 0)
                return;

            foreach (var cp in reservadasTurno)
            {
                if (cp.Promocion == null)
                    continue;

                var reqSrv = (cp.Promocion.PromoServicios ?? Enumerable.Empty<PromoServicio>())
                    .Select(ps => ps.IdServicio)
                    .ToList();

                var shadow = new ClientePromocion
                {
                    IdClientePromocion = cp.IdClientePromocion,
                    IdPromocion = cp.IdPromocion,
                    IdCliente = cp.IdCliente,
                    IdTurno = null,
                    Estado = EstadosClientePromocion.Disponible,
                    FechaAsignacion = cp.FechaAsignacion
                };

                var eval = _promocionService.ValidarCondicionesPromocion(
                    cp.Promocion,
                    reqSrv,
                    new ContextoEvaluacionPromocionDto
                    {
                        FechaPrestacion = fecha,
                        ServiciosSolicitados = serviciosDto,
                        IdCliente = idCliente,
                        RequiereAsignacionCliente = true
                    },
                    shadow);

                if (!eval.EsAplicable)
                    continue;

                resultado.EvaluacionPromociones.PromocionesNoAplicables
                    .RemoveAll(p => p.IdPromocion == cp.IdPromocion);

                if (!resultado.EvaluacionPromociones.PromocionesAplicables.Any(p => p.IdPromocion == cp.IdPromocion))
                    resultado.EvaluacionPromociones.PromocionesAplicables.Add(eval);

                if (idPromocionSeleccionada == cp.IdPromocion)
                {
                    if (!string.IsNullOrWhiteSpace(resultado.MotivoPromocionInvalidada))
                        resultado.MensajesDisponibilidad.Remove(resultado.MotivoPromocionInvalidada);

                    resultado.PromocionSeleccionadaEvaluada = eval;
                    resultado.Descuento = eval.ImporteDescuento;
                    resultado.TotalEstimado = eval.ImporteFinal;
                    resultado.PromocionSeleccionadaInvalidada = false;
                    resultado.MotivoPromocionInvalidada = null;
                }
            }
        }

        public async Task<TurnoSimulacionResultadoVm> SimularReservaClienteAsync(
            TurnoSimulacionRequestDto dto,
            int idCliente)
        {
            var hoyLocal = HoySalonLocal();
            var fechaEval = dto.Fecha == default ? hoyLocal : dto.Fecha;
            var asignacionesLimpias = (dto.Asignaciones ?? new List<AsignacionServicioPeluqueroDto>())
                .Where(a => a.IdServicio > 0)
                .ToList();

            var req = new TurnoSimulacionRequestDto
            {
                IdClienteExistente = idCliente > 0 ? idCliente : null,
                IdTurnoExcluir = dto.IdTurnoExcluir,
                IdPromocionSeleccionada = dto.IdPromocionSeleccionada,
                Fecha = fechaEval,
                HoraInicio = dto.HoraInicio,
                HoraFinManual = null,
                EsAtencionEspontanea = false,
                Asignaciones = asignacionesLimpias
            };

            var resultado = await SimularReservaAsync(req, actor: null);

            if (dto.IdTurnoExcluir.HasValue && dto.IdTurnoExcluir.Value > 0 && idCliente > 0)
            {
                var idsServicios = asignacionesLimpias.Select(a => a.IdServicio).Distinct().ToList();
                await ReevaluarPromocionesReservadasEnEdicionAsync(
                    resultado,
                    dto.IdTurnoExcluir.Value,
                    idCliente,
                    fechaEval,
                    idsServicios,
                    dto.IdPromocionSeleccionada);
            }

            resultado.EsReservaFutura = fechaEval > hoyLocal;

            var ahoraLocal = AhoraSalonLocal();
            var horaActual = TimeOnly.FromDateTime(ahoraLocal);
            if (fechaEval < hoyLocal || (fechaEval == hoyLocal && dto.HoraInicio.HasValue && dto.HoraInicio.Value <= horaActual))
            {
                resultado.MensajesDisponibilidad.Add("Solo podés seleccionar fechas y horarios posteriores al momento actual.");
            }

            if (!resultado.StockInsumosSuficiente)
            {
                resultado.ConflictosInsumos = new List<string>
                {
                    "Los insumos necesarios no cuentan con disponibilidad suficiente para la fecha seleccionada."
                };
                resultado.MensajesDisponibilidad.Add("Uno o más servicios seleccionados no están disponibles por falta de insumos.");
            }
            else
            {
                resultado.ConflictosInsumos = new List<string>();
            }

            if (resultado.ConflictosEquipamiento.Count > 0)
            {
                resultado.ConflictosEquipamiento = new List<string>
                {
                    "El equipamiento necesario no se encuentra disponible en ese horario."
                };
            }

            if (idCliente > 0 &&
                dto.HoraInicio.HasValue &&
                resultado.HoraFinEfectiva.HasValue &&
                resultado.HoraFinEfectiva.Value > dto.HoraInicio.Value)
            {
                var solapamiento = await BuscarSolapamientoActivoClienteAsync(
                    idCliente,
                    fechaEval,
                    dto.HoraInicio.Value,
                    resultado.HoraFinEfectiva.Value,
                    dto.IdTurnoExcluir);

                if (solapamiento != null)
                {
                    resultado.MensajesDisponibilidad.Add(
                        $"Ya tenés otro turno activo reservado ({solapamiento.Hora_Inicio:HH:mm} - {solapamiento.Hora_Fin:HH:mm}) que se superpone con este horario.");
                }
            }

            // Ocultar información interna de inventario, stock exacto, vencimientos y equipamiento al cliente
            resultado.InsumosRequeridos.Clear();
            resultado.AdvertenciasInsumos.Clear();
            resultado.EquipamientosRequeridos.Clear();
            resultado.PromocionesPendientesCliente.Clear();
            resultado.MensajesDisponibilidad = resultado.MensajesDisponibilidad
                .Select(SanitizarMensajeDisponibilidadCliente)
                .Distinct()
                .ToList();

            resultado.Valido = dto.HoraInicio.HasValue &&
                               resultado.HoraFinEfectiva.HasValue &&
                               resultado.HoraFinEfectiva.Value > dto.HoraInicio.Value &&
                               resultado.StockInsumosSuficiente &&
                               !resultado.PromocionSeleccionadaInvalidada &&
                               resultado.MensajesDisponibilidad.Count == 0 &&
                               resultado.ConflictosEquipamiento.Count == 0;

            return resultado;
        }

        public async Task<ServiceResult<Turno>> ReservarTurnoClienteAsync(
            AutogestionReservaTurnoDto dto,
            int idUsuarioCliente,
            int idCliente)
        {
            if (idUsuarioCliente <= 0 || idCliente <= 0)
                return ServiceResult<Turno>.Fail("No se pudo verificar la identidad del cliente autenticado.");

            var clienteValido = await _context.Clientes
                .Include(c => c.Usuario)
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == idCliente &&
                                          c.IdUsuario == idUsuarioCliente &&
                                          c.Usuario != null &&
                                          c.Usuario.Estado == EstadosRegistro.Activo);

            if (clienteValido == null)
                return ServiceResult<Turno>.Fail("Tu cuenta de cliente no se encuentra activa o habilitada para reservar.");

            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var horaActual = TimeOnly.FromDateTime(ahoraLocal);
            if (dto.Fecha < hoyLocal || (dto.Fecha == hoyLocal && dto.HoraInicio <= horaActual))
                return ServiceResult<Turno>.Fail("No podés reservar un turno en una fecha u horario pasado.", nameof(dto.HoraInicio));

            var valid = await ValidarEntradaReservaOEdicionAsync(
                cantidadPersonas: 1,
                esAtencionEspontanea: false,
                esEdicion: false,
                dto.Fecha,
                dto.HoraInicio,
                horaFinManual: null,
                confirmarDuracionMenor: false,
                dto.Asignaciones,
                actor: null);

            if (valid.Error != null)
                return ServiceResult<Turno>.Fail(valid.Error.Message, valid.Error.FieldErrors.Keys.FirstOrDefault());

            var asignaciones = valid.AsignacionesNormalizadas;
            var idsPeluqueros = asignaciones.Select(a => a.IdPeluquero).Distinct().ToList();
            var idsServicios = asignaciones.Select(a => a.IdServicio).Distinct().ToList();
            var reqEquipamiento = await CalcularRequerimientosEquipamientoTurnoAsync(asignaciones);

            var lockKeys = new List<long> { ClienteService.CalcularClaveLockCliente(idCliente) };
            lockKeys.AddRange(idsPeluqueros.Select(idP => BuildPeluqueroDiaLockKey(idP, dto.Fecha)));
            lockKeys.AddRange(reqEquipamiento.Keys.Select(idEq => BuildEquipamientoDiaLockKey(idEq, dto.Fecha)));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLocksAdvisoryAsync(lockKeys);

                foreach (var asig in asignaciones)
                {
                    var habilitado = await _context.PeluqueroServicios
                        .AsNoTracking()
                        .AnyAsync(ps => ps.PeluqueroId == asig.IdPeluquero && ps.ServicioId == asig.IdServicio);

                    if (!habilitado)
                    {
                        await tx.RollbackAsync();
                        var srvNombre = valid.Servicios.First(s => s.Id_servicio == asig.IdServicio).Nombre;
                        return ServiceResult<Turno>.Fail($"El profesional seleccionado no realiza el servicio '{srvNombre}'.");
                    }

                    var disp = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                        asig.IdPeluquero,
                        dto.Fecha,
                        dto.HoraInicio,
                        valid.HoraFinEfectiva);

                    if (!disp.EstaDisponible)
                    {
                        await tx.RollbackAsync();
                        return ServiceResult<Turno>.Fail(SanitizarMotivoPeluqueroCliente(disp.MotivoNoDisponible));
                    }
                }

                var (eqOk, _, _) = await ValidarDisponibilidadEquipamientoAsync(
                    dto.Fecha,
                    dto.HoraInicio,
                    valid.HoraFinEfectiva,
                    asignaciones);

                if (!eqOk)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El equipamiento necesario no está disponible en el horario seleccionado.");
                }

                var (_, confInsumos, _) = await ObtenerInsumosRequeridosParaServiciosAsync(idsServicios, dto.Fecha);
                if (confInsumos.Count > 0)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("Uno o más servicios seleccionados no cuentan con insumos disponibles para esa fecha.");
                }

                var solapamiento = await BuscarSolapamientoActivoClienteAsync(
                    idCliente,
                    dto.Fecha,
                    dto.HoraInicio,
                    valid.HoraFinEfectiva);

                if (solapamiento != null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail(
                        $"Ya tenés otro turno activo reservado ({solapamiento.Hora_Inicio:HH:mm} - {solapamiento.Hora_Fin:HH:mm}) en ese horario.");
                }

                ResultadoEvaluacionPromocionVm? promoEval = null;
                ClientePromocion? clientePromoAReservar = null;
                if (dto.IdPromocionSeleccionada.HasValue && dto.IdPromocionSeleccionada.Value > 0)
                {
                    var esPromoPersonalizada = await _context.ClientePromociones
                        .AsNoTracking()
                        .AnyAsync(cp => cp.IdPromocion == dto.IdPromocionSeleccionada.Value);

                    promoEval = await _promocionService.EvaluarPromocionAsync(
                        dto.IdPromocionSeleccionada.Value,
                        dto.Fecha,
                        idsServicios,
                        idCliente,
                        requiereAsignacionCliente: esPromoPersonalizada);

                    if (promoEval == null || !promoEval.EsAplicable)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<Turno>.Fail(
                            promoEval?.MotivosRechazo.FirstOrDefault() ?? "La promoción seleccionada no es válida para tu reserva.",
                            nameof(dto.IdPromocionSeleccionada));
                    }

                    clientePromoAReservar = await BuscarClientePromocionDisponibleAsync(
                        dto.IdPromocionSeleccionada.Value,
                        idCliente);
                }

                var observacion = TrimOrNull(dto.Observacion);
                var turno = new Turno
                {
                    IdCliente = idCliente,
                    Fecha = dto.Fecha,
                    Hora_Inicio = dto.HoraInicio,
                    Hora_Fin = valid.HoraFinEfectiva,
                    Estado = EstadosTurno.Reservado,
                    Observacion = observacion
                };

                _context.Turnos.Add(turno);
                await _context.SaveChangesAsync();

                foreach (var asig in asignaciones)
                {
                    _context.TurnoDetalles.Add(new TurnoDetalles
                    {
                        Id_Turno = turno.Id_Turno,
                        Id_Servicio = asig.IdServicio,
                        Id_Peluquero = asig.IdPeluquero
                    });
                }

                if (clientePromoAReservar != null)
                {
                    clientePromoAReservar.IdTurno = turno.Id_Turno;
                    clientePromoAReservar.Estado = EstadosClientePromocion.Reservada;
                }

                var subtotal = Math.Round(valid.Servicios.Sum(s => s.Precio), 2, MidpointRounding.AwayFromZero);
                var descuento = promoEval?.ImporteDescuento ?? 0m;
                var totalEstimado = promoEval?.ImporteFinal ?? subtotal;

                _auditoriaService.AgregarSinGuardar(
                    idUsuarioCliente,
                    "AltaTurnoCliente",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    ConstruirAuditoriaTurnoClienteJson(
                        turno.Id_Turno,
                        idCliente,
                        turno.Fecha,
                        turno.Hora_Inicio,
                        turno.Hora_Fin,
                        asignaciones.Count,
                        subtotal,
                        descuento,
                        totalEstimado,
                        promoEval,
                        observacion));

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Turno>.Ok(turno, $"Tu turno #{turno.Id_Turno} fue reservado correctamente para el {turno.Fecha:dd/MM/yyyy} a las {turno.Hora_Inicio:HH:mm}.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Turno>.Fail("No se pudo completar la reserva del turno por un problema de disponibilidad o concurrencia.");
            }
        }

        public async Task<ServiceResult<Turno>> ModificarTurnoClienteAsync(
            AutogestionModificarTurnoDto dto,
            int idUsuarioCliente,
            int idCliente)
        {
            if (dto.IdTurno <= 0 || idUsuarioCliente <= 0 || idCliente <= 0)
                return ServiceResult<Turno>.Fail("Solicitud inválida para modificar el turno.");

            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var horaActual = TimeOnly.FromDateTime(ahoraLocal);
            if (dto.Fecha < hoyLocal || (dto.Fecha == hoyLocal && dto.HoraInicio <= horaActual))
                return ServiceResult<Turno>.Fail("No podés reprogramar el turno a una fecha u horario pasado.", nameof(dto.HoraInicio));

            var valid = await ValidarEntradaReservaOEdicionAsync(
                cantidadPersonas: 1,
                esAtencionEspontanea: false,
                esEdicion: true,
                dto.Fecha,
                dto.HoraInicio,
                horaFinManual: null,
                confirmarDuracionMenor: false,
                dto.Asignaciones,
                actor: null,
                permitirHoraPasadaEdicion: false);

            if (valid.Error != null)
                return ServiceResult<Turno>.Fail(valid.Error.Message, valid.Error.FieldErrors.Keys.FirstOrDefault());

            var asignaciones = valid.AsignacionesNormalizadas;
            var idsPeluquerosNuevos = asignaciones.Select(a => a.IdPeluquero).Distinct().ToList();
            var idsServiciosNuevos = asignaciones.Select(a => a.IdServicio).Distinct().ToList();
            var reqEquipamiento = await CalcularRequerimientosEquipamientoTurnoAsync(asignaciones);

            var lockKeys = new List<long>
            {
                BuildTurnoLockKey(dto.IdTurno),
                ClienteService.CalcularClaveLockCliente(idCliente)
            };
            lockKeys.AddRange(idsPeluquerosNuevos.Select(idP => BuildPeluqueroDiaLockKey(idP, dto.Fecha)));
            lockKeys.AddRange(reqEquipamiento.Keys.Select(idEq => BuildEquipamientoDiaLockKey(idEq, dto.Fecha)));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLocksAdvisoryAsync(lockKeys);

                var turno = await _context.Turnos
                    .Include(t => t.Detalles)
                    .Include(t => t.ClientePromociones)
                    .Include(t => t.Ventas)
                    .FirstOrDefaultAsync(t => t.Id_Turno == dto.IdTurno);

                if (turno == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El turno indicado no existe.");
                }

                if (turno.IdCliente != idCliente)
                {
                    await tx.RollbackAsync();
                    await _auditoriaService.RegistrarAsync(
                        idUsuarioCliente,
                        "AccesoDenegado",
                        "Turno",
                        ResultadosAuditoria.Error,
                        $"Intento no autorizado de modificar turno #{turno.Id_Turno} por cliente #{idCliente} (usuario #{idUsuarioCliente}).");
                    return ServiceResult<Turno>.Fail("No tenés permiso para modificar este turno.");
                }

                if (!string.Equals(turno.Estado, EstadosTurno.Reservado, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail($"Solo podés modificar turnos en estado Reservado (estado actual: {turno.Estado}).");
                }

                if (turno.Fecha.ToDateTime(turno.Hora_Inicio) <= ahoraLocal)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("No podés modificar un turno cuya hora de inicio ya pasó o está en curso.");
                }

                if (turno.Ventas?.Any(v => v.Estado != EstadosVentaTurno.Anulada) == true)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("No se puede modificar un turno que ya posee una venta registrada.");
                }

                var peluquerosActuales = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Id_Peluquero)
                    .Distinct()
                    .ToList();

                var locksExtras = peluquerosActuales
                    .Select(idP => BuildPeluqueroDiaLockKey(idP, turno.Fecha))
                    .Where(k => !lockKeys.Contains(k))
                    .ToList();
                if (locksExtras.Count > 0)
                    await AdquirirLocksAdvisoryAsync(locksExtras);

                foreach (var asig in asignaciones)
                {
                    var habilitado = await _context.PeluqueroServicios
                        .AsNoTracking()
                        .AnyAsync(ps => ps.PeluqueroId == asig.IdPeluquero && ps.ServicioId == asig.IdServicio);

                    if (!habilitado)
                    {
                        await tx.RollbackAsync();
                        var srvNombre = valid.Servicios.First(s => s.Id_servicio == asig.IdServicio).Nombre;
                        return ServiceResult<Turno>.Fail($"El profesional seleccionado no realiza el servicio '{srvNombre}'.");
                    }

                    var disp = await _agendaService.VerificarDisponibilidadEfectivaAsync(
                        asig.IdPeluquero,
                        dto.Fecha,
                        dto.HoraInicio,
                        valid.HoraFinEfectiva,
                        idTurnoExcluir: turno.Id_Turno);

                    if (!disp.EstaDisponible)
                    {
                        await tx.RollbackAsync();
                        return ServiceResult<Turno>.Fail(SanitizarMotivoPeluqueroCliente(disp.MotivoNoDisponible));
                    }
                }

                var (eqOk, _, _) = await ValidarDisponibilidadEquipamientoAsync(
                    dto.Fecha,
                    dto.HoraInicio,
                    valid.HoraFinEfectiva,
                    asignaciones,
                    idTurnoExcluir: turno.Id_Turno);

                if (!eqOk)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El equipamiento necesario no está disponible en el horario seleccionado.");
                }

                var (_, confInsumos, _) = await ObtenerInsumosRequeridosParaServiciosAsync(idsServiciosNuevos, dto.Fecha);
                if (confInsumos.Count > 0)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("Uno o más servicios seleccionados no cuentan con insumos disponibles para esa fecha.");
                }

                var solapamiento = await BuscarSolapamientoActivoClienteAsync(
                    idCliente,
                    dto.Fecha,
                    dto.HoraInicio,
                    valid.HoraFinEfectiva,
                    idTurnoExcluir: turno.Id_Turno);

                if (solapamiento != null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail(
                        $"Ya tenés otro turno activo reservado ({solapamiento.Hora_Inicio:HH:mm} - {solapamiento.Hora_Fin:HH:mm}) que se superpone con ese horario.");
                }

                var promosReservadasPrevias = (turno.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                    .Where(cp => cp.Estado == EstadosClientePromocion.Reservada)
                    .ToList();

                ResultadoEvaluacionPromocionVm? nuevaEval = null;
                if (dto.IdPromocionSeleccionada.HasValue && dto.IdPromocionSeleccionada.Value > 0)
                {
                    foreach (var cpPrev in promosReservadasPrevias.Where(cp => cp.IdPromocion == dto.IdPromocionSeleccionada.Value && cp.IdCliente == idCliente))
                    {
                        cpPrev.IdTurno = null;
                        cpPrev.Estado = EstadosClientePromocion.Disponible;
                        await _context.SaveChangesAsync();
                    }

                    var esPromoPersonalizadaEdit = await _context.ClientePromociones
                        .AsNoTracking()
                        .AnyAsync(cp => cp.IdPromocion == dto.IdPromocionSeleccionada.Value);

                    nuevaEval = await _promocionService.EvaluarPromocionAsync(
                        dto.IdPromocionSeleccionada.Value,
                        dto.Fecha,
                        idsServiciosNuevos,
                        idCliente,
                        requiereAsignacionCliente: esPromoPersonalizadaEdit);

                    if (nuevaEval == null || !nuevaEval.EsAplicable)
                    {
                        await tx.RollbackAsync();
                        _context.ChangeTracker.Clear();
                        return ServiceResult<Turno>.Fail(
                            nuevaEval?.MotivosRechazo.FirstOrDefault() ?? "La promoción seleccionada ya no es aplicable tras los cambios realizados.",
                            nameof(dto.IdPromocionSeleccionada));
                    }
                }

                foreach (var cpPrev in promosReservadasPrevias)
                {
                    if (nuevaEval == null || cpPrev.IdPromocion != nuevaEval.IdPromocion || cpPrev.IdCliente != idCliente)
                    {
                        cpPrev.IdTurno = null;
                        cpPrev.Estado = EstadosClientePromocion.Disponible;
                    }
                }

                if (nuevaEval != null && nuevaEval.EsAplicable)
                {
                    var cpNueva = await BuscarClientePromocionDisponibleAsync(nuevaEval.IdPromocion, idCliente);
                    if (cpNueva != null)
                    {
                        cpNueva.IdTurno = turno.Id_Turno;
                        cpNueva.Estado = EstadosClientePromocion.Reservada;
                    }
                }

                var observacion = TrimOrNull(dto.Observacion);
                turno.Fecha = dto.Fecha;
                turno.Hora_Inicio = dto.HoraInicio;
                turno.Hora_Fin = valid.HoraFinEfectiva;
                turno.Observacion = observacion;

                var detallesActuales = (turno.Detalles ?? Enumerable.Empty<TurnoDetalles>()).ToList();
                _context.TurnoDetalles.RemoveRange(detallesActuales);
                await _context.SaveChangesAsync();

                foreach (var asig in asignaciones)
                {
                    _context.TurnoDetalles.Add(new TurnoDetalles
                    {
                        Id_Turno = turno.Id_Turno,
                        Id_Servicio = asig.IdServicio,
                        Id_Peluquero = asig.IdPeluquero
                    });
                }

                var subtotal = Math.Round(valid.Servicios.Sum(s => s.Precio), 2, MidpointRounding.AwayFromZero);
                var descuento = nuevaEval?.ImporteDescuento ?? 0m;
                var totalEstimado = nuevaEval?.ImporteFinal ?? subtotal;

                _auditoriaService.AgregarSinGuardar(
                    idUsuarioCliente,
                    "ModificacionTurnoCliente",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    ConstruirAuditoriaTurnoClienteJson(
                        turno.Id_Turno,
                        idCliente,
                        turno.Fecha,
                        turno.Hora_Inicio,
                        turno.Hora_Fin,
                        asignaciones.Count,
                        subtotal,
                        descuento,
                        totalEstimado,
                        nuevaEval,
                        observacion));

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Turno>.Ok(turno, $"Tu turno #{turno.Id_Turno} fue modificado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Turno>.Fail("No se pudo modificar el turno. Tu reserva original se mantuvo sin cambios.");
            }
        }

        public async Task<ServiceResult<Turno>> CancelarTurnoClienteAsync(
            int idTurno,
            int idUsuarioCliente,
            int idCliente,
            string? motivo = null)
        {
            if (idTurno <= 0 || idUsuarioCliente <= 0 || idCliente <= 0)
                return ServiceResult<Turno>.Fail("Identificador de turno inválido.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLocksAdvisoryAsync([
                    BuildTurnoLockKey(idTurno),
                    ClienteService.CalcularClaveLockCliente(idCliente)
                ]);

                var turno = await _context.Turnos
                    .Include(t => t.ClientePromociones)
                    .Include(t => t.Ventas)
                    .FirstOrDefaultAsync(t => t.Id_Turno == idTurno);

                if (turno == null)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El turno indicado no existe.");
                }

                if (turno.IdCliente != idCliente)
                {
                    await tx.RollbackAsync();
                    await _auditoriaService.RegistrarAsync(
                        idUsuarioCliente,
                        "AccesoDenegado",
                        "Turno",
                        ResultadosAuditoria.Error,
                        $"Intento no autorizado de cancelar turno #{turno.Id_Turno} por cliente #{idCliente} (usuario #{idUsuarioCliente}).");
                    return ServiceResult<Turno>.Fail("No tenés permiso para cancelar este turno.");
                }

                if (turno.Estado == EstadosTurno.Cancelado)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("El turno ya se encuentra cancelado.");
                }

                if (!string.Equals(turno.Estado, EstadosTurno.Reservado, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail($"Solo podés cancelar turnos en estado Reservado (estado actual: {turno.Estado}).");
                }

                var ahoraLocal = AhoraSalonLocal();
                if (turno.Fecha.ToDateTime(turno.Hora_Inicio) <= ahoraLocal)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("No podés cancelar un turno cuya hora de inicio ya pasó o está en curso.");
                }

                if (turno.Ventas?.Any(v => v.Estado != EstadosVentaTurno.Anulada) == true)
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Turno>.Fail("No se puede cancelar un turno que ya posee una venta registrada.");
                }

                turno.Estado = EstadosTurno.Cancelado;
                var motivoLimpio = TrimOrNull(motivo);
                if (!string.IsNullOrWhiteSpace(motivoLimpio))
                {
                    turno.Observacion = string.IsNullOrWhiteSpace(turno.Observacion)
                        ? $"[Cancelación cliente] {motivoLimpio}"
                        : $"{turno.Observacion} | [Cancelación cliente] {motivoLimpio}";
                }

                foreach (var cp in (turno.ClientePromociones ?? Enumerable.Empty<ClientePromocion>())
                    .Where(c => c.Estado == EstadosClientePromocion.Reservada))
                {
                    cp.IdTurno = null;
                    cp.Estado = EstadosClientePromocion.Disponible;
                }

                _auditoriaService.AgregarSinGuardar(
                    idUsuarioCliente,
                    "CancelacionTurnoCliente",
                    "Turno",
                    ResultadosAuditoria.Exito,
                    $"Cancelación voluntaria de turno #{turno.Id_Turno} por cliente #{idCliente} ({turno.Fecha:yyyy-MM-dd} {turno.Hora_Inicio:HH:mm}-{turno.Hora_Fin:HH:mm}).{(motivoLimpio != null ? $" Motivo: {motivoLimpio}" : string.Empty)}");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Turno>.Ok(turno, $"Tu turno #{turno.Id_Turno} fue cancelado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Turno>.Fail("No se pudo cancelar el turno en este momento.");
            }
        }
    }
}

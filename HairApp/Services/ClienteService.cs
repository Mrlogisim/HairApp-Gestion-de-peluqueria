using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    public class ClienteOperacionResult<T> : ServiceResult<T>
    {
        public bool RequiereConfirmacionTelefono { get; private set; }
        public List<ClienteTelefonoCoincidenciaVm> CoincidenciasTelefono { get; private set; } = new();
        public List<ClienteTurnoBloqueanteVm> TurnosBloqueantes { get; private set; } = new();

        public new static ClienteOperacionResult<T> Ok(T data, string message) => new()
        {
            Succeeded = true,
            Data = data,
            Message = message
        };

        public new static ClienteOperacionResult<T> Fail(string message, string? field = null)
        {
            var result = new ClienteOperacionResult<T>
            {
                Succeeded = false,
                Message = message
            };
            if (!string.IsNullOrWhiteSpace(field))
                result.FieldErrors[field] = message;
            return result;
        }

        public static ClienteOperacionResult<T> WarnTelefono(
            string message,
            List<ClienteTelefonoCoincidenciaVm> coincidencias)
        {
            var result = new ClienteOperacionResult<T>
            {
                Succeeded = false,
                Message = message,
                RequiereConfirmacionTelefono = true,
                CoincidenciasTelefono = coincidencias
            };
            result.FieldErrors["Telefono"] = message;
            return result;
        }

        public static ClienteOperacionResult<T> BlockBaja(
            string message,
            List<ClienteTurnoBloqueanteVm> bloqueantes)
        {
            var result = new ClienteOperacionResult<T>
            {
                Succeeded = false,
                Message = message,
                TurnosBloqueantes = bloqueantes
            };
            return result;
        }
    }

    public class ClienteService
    {
        private readonly ApplicationDbContext _context;
        private readonly RolService _rolService;
        private readonly AuditoriaService _auditoriaService;
        private readonly CuentaClienteAuditoriaService _cuentaAuditoriaService;
        private readonly UserManager<Usuario>? _userManager;

        private static readonly TimeZoneInfo SalonTimeZone = ResolverZonaHorariaSalon();

        private static TimeZoneInfo ResolverZonaHorariaSalon()
        {
            foreach (var tzId in new[] { "America/Argentina/Buenos_Aires", "Argentina Standard Time" })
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

        private static DateTime AhoraSalonLocal() =>
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SalonTimeZone);

        private static DateOnly HoySalonLocal() =>
            DateOnly.FromDateTime(AhoraSalonLocal());

        public ClienteService(
            ApplicationDbContext context,
            RolService rolService,
            AuditoriaService? auditoriaService = null,
            CuentaClienteAuditoriaService? cuentaAuditoriaService = null,
            UserManager<Usuario>? userManager = null)
        {
            _context = context;
            _rolService = rolService;
            _auditoriaService = auditoriaService ?? new AuditoriaService(context);
            _cuentaAuditoriaService = cuentaAuditoriaService ?? new CuentaClienteAuditoriaService(context, _auditoriaService);
            _userManager = userManager;
        }

        private static string NormalizarTexto(string? texto) =>
            string.IsNullOrWhiteSpace(texto) ? string.Empty : Regex.Replace(texto.Trim(), @"\s+", " ");

        private static string? TrimOrNull(string? texto) =>
            string.IsNullOrWhiteSpace(texto) ? null : NormalizarTexto(texto);

        public static string NormalizarDni(string? dni) =>
            string.IsNullOrWhiteSpace(dni)
                ? string.Empty
                : Regex.Replace(dni.Trim(), @"[\s\.\-]", string.Empty).ToUpperInvariant();

        public static string SoloDigitos(string? telefono) =>
            string.IsNullOrWhiteSpace(telefono) ? string.Empty : Regex.Replace(telefono, @"\D", string.Empty);

        public static string NormalizarEmail(string? email) =>
            string.IsNullOrWhiteSpace(email) ? string.Empty : email.Trim().ToLowerInvariant();

        private static bool EsEmailValido(string email) =>
            !string.IsNullOrWhiteSpace(email) && new EmailAddressAttribute().IsValid(email);

        private static bool TieneCredencialesWeb(Usuario u) =>
            !string.IsNullOrEmpty(u.PasswordHash);

        private static string ObtenerEtiquetaAcceso(bool tieneCuentaWeb, bool esIdentificado)
        {
            if (tieneCuentaWeb)
                return "Con cuenta web";
            return esIdentificado ? "Presencial identificado" : "Presencial con datos básicos";
        }

        private static string ObtenerEtiquetaIdentificacion(string? dni, string? telefono)
        {
            var tieneDni = !string.IsNullOrWhiteSpace(dni);
            var tieneTel = !string.IsNullOrWhiteSpace(telefono);
            if (tieneDni && tieneTel)
                return "DNI y teléfono";
            if (tieneDni)
                return "Solo DNI";
            if (tieneTel)
                return "Solo teléfono";
            return "Sin DNI ni teléfono";
        }

        // ------------------------------------------------------------------
        // Lock transaccional determinista en PostgreSQL compartido con Turnos
        // ------------------------------------------------------------------
        public static long CalcularClaveLockCliente(int idCliente) =>
            (5L << 56) | (uint)idCliente;

        public async Task AdquirirLockClienteEnTransaccionAsync(int idCliente)
        {
            if (idCliente <= 0 || !_context.Database.IsNpgsql())
                return;

            var key = CalcularClaveLockCliente(idCliente);
            await _context.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({key})");
        }

        // ------------------------------------------------------------------
        // Consultas administrativas (búsqueda, filtros, ordenamiento, KPIs, paginación)
        // ------------------------------------------------------------------
        public async Task<ClienteListadoVm> BuscarAdminAsync(ClienteFiltroDto? filtroRaw)
        {
            var filtro = filtroRaw ?? new ClienteFiltroDto();
            var estadoNorm = (filtro.Estado ?? "todos").Trim().ToLowerInvariant();
            if (estadoNorm is not ("todos" or "activos" or "inactivos" or "activo" or "inactivo"))
                estadoNorm = "todos";
            if (estadoNorm == "activo") estadoNorm = "activos";
            if (estadoNorm == "inactivo") estadoNorm = "inactivos";

            var accesoNorm = (filtro.TipoAcceso ?? "todos").Trim().ToLowerInvariant();
            if (accesoNorm is not ("todos" or "presencial" or "web"))
                accesoNorm = "todos";

            var identNorm = (filtro.NivelIdentificacion ?? "todos").Trim().ToLowerInvariant();
            if (identNorm is not ("todos" or "identificados" or "basicos"))
                identNorm = "todos";

            var ordenNorm = (filtro.Orden ?? "nombre_asc").Trim().ToLowerInvariant();
            if (ordenNorm is not ("nombre_asc" or "nombre_desc" or "ultima_visita_desc"))
                ordenNorm = "nombre_asc";

            var tamPagina = filtro.TamPagina <= 0 ? 10 : Math.Min(filtro.TamPagina, 100);
            var pagina = filtro.Pagina < 1 ? 1 : filtro.Pagina;
            var busquedaNorm = TrimOrNull(filtro.Busqueda);

            filtro.Estado = estadoNorm;
            filtro.TipoAcceso = accesoNorm;
            filtro.NivelIdentificacion = identNorm;
            filtro.Orden = ordenNorm;
            filtro.TamPagina = tamPagina;
            filtro.Pagina = pagina;
            filtro.Busqueda = busquedaNorm;

            var baseQuery = _context.Clientes
                .AsNoTracking()
                .Where(c => c.Usuario != null);

            // KPIs del padrón completo calculados dinámicamente desde base de datos
            var totalClientes = await baseQuery.CountAsync();
            var totalActivos = await baseQuery.CountAsync(c => c.Usuario!.Estado == EstadosRegistro.Activo);
            var totalInactivos = totalClientes - totalActivos;
            var totalConWeb = await baseQuery.CountAsync(c => c.Usuario!.PasswordHash != null && c.Usuario.PasswordHash != "");
            var totalPresenciales = totalClientes - totalConWeb;
            var totalSinIdent = await baseQuery.CountAsync(c =>
                (c.Usuario!.PasswordHash == null || c.Usuario.PasswordHash == "") &&
                (c.Usuario.Dni == null || c.Usuario.Dni == "") &&
                (c.Usuario.Telefono == null || c.Usuario.Telefono == ""));

            var filtered = baseQuery;

            if (estadoNorm == "activos")
                filtered = filtered.Where(c => c.Usuario!.Estado == EstadosRegistro.Activo);
            else if (estadoNorm == "inactivos")
                filtered = filtered.Where(c => c.Usuario!.Estado == EstadosRegistro.Inactivo);

            if (accesoNorm == "web")
                filtered = filtered.Where(c => c.Usuario!.PasswordHash != null && c.Usuario.PasswordHash != "");
            else if (accesoNorm == "presencial")
                filtered = filtered.Where(c => c.Usuario!.PasswordHash == null || c.Usuario.PasswordHash == "");

            if (identNorm == "identificados")
                filtered = filtered.Where(c =>
                    (c.Usuario!.Dni != null && c.Usuario.Dni != "") ||
                    (c.Usuario.Telefono != null && c.Usuario.Telefono != ""));
            else if (identNorm == "basicos")
                filtered = filtered.Where(c =>
                    (c.Usuario!.Dni == null || c.Usuario.Dni == "") &&
                    (c.Usuario.Telefono == null || c.Usuario.Telefono == ""));

            if (!string.IsNullOrWhiteSpace(busquedaNorm))
            {
                var termLower = busquedaNorm.ToLowerInvariant();
                var dniTerm = NormalizarDni(busquedaNorm).ToLowerInvariant();
                var telDigits = SoloDigitos(busquedaNorm);
                var tieneDniTerm = !string.IsNullOrEmpty(dniTerm);
                var tieneTelDigits = telDigits.Length >= 4;

                filtered = filtered.Where(c =>
                    c.Usuario!.Nombre.ToLower().Contains(termLower) ||
                    c.Usuario.Apellido.ToLower().Contains(termLower) ||
                    (c.Usuario.Nombre + " " + c.Usuario.Apellido).ToLower().Contains(termLower) ||
                    (c.Usuario.Apellido + " " + c.Usuario.Nombre).ToLower().Contains(termLower) ||
                    (c.Usuario.Email != null && c.Usuario.Email.ToLower().Contains(termLower)) ||
                    (c.Usuario.Dni != null && (
                        c.Usuario.Dni.ToLower().Contains(termLower) ||
                        (tieneDniTerm && c.Usuario.Dni.Replace(".", "").Replace("-", "").Replace(" ", "").ToLower().Contains(dniTerm))
                    )) ||
                    (c.Usuario.Telefono != null && (
                        c.Usuario.Telefono.ToLower().Contains(termLower) ||
                        (tieneTelDigits && c.Usuario.Telefono.Replace(" ", "").Replace("-", "").Replace("(", "").Replace(")", "").Replace("+", "").Contains(telDigits))
                    )));
            }

            var totalRegistros = await filtered.CountAsync();
            var totalPaginas = totalRegistros == 0 ? 1 : (int)Math.Ceiling(totalRegistros / (double)tamPagina);
            if (pagina > totalPaginas)
            {
                pagina = totalPaginas;
                filtro.Pagina = pagina;
            }

            var estadosFinales = new[] { EstadosTurno.Concluido, EstadosTurno.ConcluidoConTardanza };
            var estadosActivosTurno = EstadosTurno.Activos;

            var projected = filtered.Select(c => new
            {
                c.Id,
                c.IdUsuario,
                c.Usuario!.Nombre,
                c.Usuario.Apellido,
                c.Usuario.Dni,
                c.Usuario.Telefono,
                c.Usuario.Email,
                c.FechaNacimiento,
                c.Usuario.FotoPerfil,
                c.Usuario.Estado,
                TieneCuentaWeb = c.Usuario.PasswordHash != null && c.Usuario.PasswordHash != "",
                CantidadTurnosConcluidos = c.Turnos!.Count(t => estadosFinales.Contains(t.Estado)),
                CantidadTurnosPendientes = c.Turnos!.Count(t => estadosActivosTurno.Contains(t.Estado)),
                UltimaFechaConcluida = c.Turnos!
                    .Where(t => estadosFinales.Contains(t.Estado))
                    .Select(t => (DateOnly?)t.Fecha)
                    .Max(),
                UltimaHoraConcluida = c.Turnos!
                    .Where(t => estadosFinales.Contains(t.Estado))
                    .OrderByDescending(t => t.Fecha)
                    .ThenByDescending(t => t.Hora_Inicio)
                    .Select(t => (TimeOnly?)t.Hora_Inicio)
                    .FirstOrDefault()
            });

            projected = ordenNorm switch
            {
                "nombre_desc" => projected
                    .OrderByDescending(x => x.Apellido)
                    .ThenByDescending(x => x.Nombre)
                    .ThenByDescending(x => x.Id),
                "ultima_visita_desc" => projected
                    .OrderByDescending(x => x.UltimaFechaConcluida.HasValue)
                    .ThenByDescending(x => x.UltimaFechaConcluida)
                    .ThenByDescending(x => x.UltimaHoraConcluida)
                    .ThenBy(x => x.Apellido)
                    .ThenBy(x => x.Nombre)
                    .ThenBy(x => x.Id),
                _ => projected
                    .OrderBy(x => x.Apellido)
                    .ThenBy(x => x.Nombre)
                    .ThenBy(x => x.Id)
            };

            var filas = await projected
                .Skip((pagina - 1) * tamPagina)
                .Take(tamPagina)
                .ToListAsync();

            var items = filas.Select(x =>
            {
                var esIdent = !string.IsNullOrWhiteSpace(x.Dni) || !string.IsNullOrWhiteSpace(x.Telefono);
                DateTime? ultimaVisita = x.UltimaFechaConcluida.HasValue
                    ? x.UltimaFechaConcluida.Value.ToDateTime(x.UltimaHoraConcluida ?? TimeOnly.MinValue)
                    : null;

                return new ClienteItemVm
                {
                    IdCliente = x.Id,
                    IdUsuario = x.IdUsuario,
                    Nombre = x.Nombre,
                    Apellido = x.Apellido,
                    NombreCompleto = $"{x.Nombre} {x.Apellido}".Trim(),
                    Dni = x.Dni,
                    Telefono = x.Telefono,
                    Email = x.Email,
                    FechaNacimiento = x.FechaNacimiento,
                    FotoPerfil = x.FotoPerfil,
                    Estado = x.Estado,
                    TieneCuentaWeb = x.TieneCuentaWeb,
                    EsIdentificado = esIdent,
                    TipoAccesoEtiqueta = ObtenerEtiquetaAcceso(x.TieneCuentaWeb, esIdent),
                    NivelIdentificacionEtiqueta = ObtenerEtiquetaIdentificacion(x.Dni, x.Telefono),
                    CantidadTurnosConcluidos = x.CantidadTurnosConcluidos,
                    CantidadTurnosPendientes = x.CantidadTurnosPendientes,
                    UltimaVisitaConcluida = ultimaVisita
                };
            }).ToList();

            return new ClienteListadoVm
            {
                Items = items,
                Filtro = filtro,
                TotalRegistros = totalRegistros,
                TotalPaginas = totalPaginas,
                TotalClientes = totalClientes,
                TotalActivos = totalActivos,
                TotalInactivos = totalInactivos,
                TotalConCuentaWeb = totalConWeb,
                TotalPresenciales = totalPresenciales,
                TotalSinIdentificacion = totalSinIdent
            };
        }

        // ------------------------------------------------------------------
        // Consulta detallada del perfil, KPIs, historial y promociones (solo lectura)
        // ------------------------------------------------------------------
        public async Task<ClienteDetalleVm?> ObtenerDetalleAdminAsync(
            int idCliente,
            string? estadoTurno = "todos",
            int paginaHistorial = 1,
            int tamPaginaHistorial = 10,
            int? idUsuarioAdmin = null,
            bool registrarAuditoria = true)
        {
            if (idCliente <= 0)
                return null;

            var cliente = await _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.Id == idCliente);

            if (cliente?.Usuario == null)
                return null;

            var ahoraLocal = AhoraSalonLocal();
            var hoyLocal = DateOnly.FromDateTime(ahoraLocal);
            var ahoraUtc = DateTimeOffset.UtcNow;

            var turnos = await _context.Turnos
                .AsNoTracking()
                .Where(t => t.IdCliente == idCliente)
                .Include(t => t.Detalles!)
                    .ThenInclude(td => td.Servicio)
                .Include(t => t.Detalles!)
                    .ThenInclude(td => td.Peluquero!)
                        .ThenInclude(p => p.Usuario)
                .Include(t => t.Ventas!)
                    .ThenInclude(v => v.Detalles!)
                        .ThenInclude(vd => vd.Servicio)
                .OrderByDescending(t => t.Fecha)
                .ThenByDescending(t => t.Hora_Inicio)
                .ThenByDescending(t => t.Id_Turno)
                .ToListAsync();

            var clientePromos = await _context.ClientePromociones
                .AsNoTracking()
                .Where(cp => cp.IdCliente == idCliente)
                .Include(cp => cp.Promocion)
                .OrderByDescending(cp => cp.FechaAsignacion)
                .ThenByDescending(cp => cp.IdClientePromocion)
                .ToListAsync();

            // KPIs calculados sobre TODOS los turnos y ventas históricas del cliente
            var turnosConcluidosList = turnos.Where(t => EstadosTurno.EsFinalizado(t.Estado)).ToList();
            var turnosPendientesList = turnos.Where(t => EstadosTurno.EsActivo(t.Estado)).ToList();

            DateTime? ultimaVisitaConcluida = turnosConcluidosList.Count > 0
                ? turnosConcluidosList[0].Fecha.ToDateTime(turnosConcluidosList[0].Hora_Inicio)
                : null;

            decimal totalVentasRegistradas = 0m;
            foreach (var t in turnos)
            {
                var ventaActiva = t.Ventas?
                    .Where(v => !string.Equals(v.Estado, EstadosVentaTurno.Anulada, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(v => v.FechaHora)
                    .FirstOrDefault();

                if (ventaActiva != null)
                    totalVentasRegistradas += ventaActiva.Total;
            }

            var promocionesDisponibles = clientePromos.Count(cp =>
                string.Equals(cp.Estado, EstadosClientePromocion.Disponible, StringComparison.OrdinalIgnoreCase) &&
                cp.IdTurno == null &&
                cp.Promocion != null &&
                string.Equals(cp.Promocion.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase) &&
                cp.Promocion.FechaFin >= hoyLocal);

            // Turnos pendientes sin resolver que bloquean baja lógica (sin filtrar vencidos por fecha)
            var turnosBloqueantes = turnosPendientesList
                .OrderBy(t => t.Fecha)
                .ThenBy(t => t.Hora_Inicio)
                .Select(t => new ClienteTurnoBloqueanteVm
                {
                    IdTurno = t.Id_Turno,
                    Fecha = t.Fecha,
                    HoraInicio = t.Hora_Inicio,
                    HoraFin = t.Hora_Fin,
                    Estado = t.Estado,
                    EstaVencidoSinResolver = t.Fecha.ToDateTime(t.Hora_Fin) < ahoraLocal,
                    ResumenServicios = string.Join(", ", (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                        .Select(d => d.Servicio?.Nombre)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Distinct())
                })
                .ToList();

            // Filtrado del historial por estado
            var filtroEstado = (estadoTurno ?? "todos").Trim().ToLowerInvariant();
            if (filtroEstado is not ("todos" or "activos" or "concluidos" or "cancelados" or "ausentes"))
                filtroEstado = "todos";

            IEnumerable<Turno> turnosFiltradosEnum = filtroEstado switch
            {
                "activos" => turnos.Where(t => EstadosTurno.EsActivo(t.Estado)),
                "concluidos" => turnos.Where(t => EstadosTurno.EsFinalizado(t.Estado)),
                "cancelados" => turnos.Where(t => string.Equals(EstadosTurno.Normalizar(t.Estado) ?? t.Estado, EstadosTurno.Cancelado, StringComparison.OrdinalIgnoreCase)),
                "ausentes" => turnos.Where(t => string.Equals(EstadosTurno.Normalizar(t.Estado) ?? t.Estado, EstadosTurno.Ausente, StringComparison.OrdinalIgnoreCase)),
                _ => turnos
            };

            var turnosFiltrados = turnosFiltradosEnum.ToList();
            if (tamPaginaHistorial <= 0) tamPaginaHistorial = 10;
            if (tamPaginaHistorial > 50) tamPaginaHistorial = 50;
            if (paginaHistorial < 1) paginaHistorial = 1;

            var totalFiltrados = turnosFiltrados.Count;
            var totalPaginasHist = totalFiltrados == 0 ? 1 : (int)Math.Ceiling(totalFiltrados / (double)tamPaginaHistorial);
            if (paginaHistorial > totalPaginasHist)
                paginaHistorial = totalPaginasHist;

            var paginaTurnos = turnosFiltrados
                .Skip((paginaHistorial - 1) * tamPaginaHistorial)
                .Take(tamPaginaHistorial)
                .ToList();

            var historialVm = new List<ClienteTurnoHistorialItemVm>(paginaTurnos.Count);
            foreach (var t in paginaTurnos)
            {
                var estadoNorm = EstadosTurno.Normalizar(t.Estado) ?? t.Estado;
                var esConcluido = EstadosTurno.EsFinalizado(estadoNorm);
                var esPendiente = EstadosTurno.EsActivo(estadoNorm);
                var esCanceladoOAusente =
                    string.Equals(estadoNorm, EstadosTurno.Cancelado, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(estadoNorm, EstadosTurno.Ausente, StringComparison.OrdinalIgnoreCase);

                var venta = t.Ventas?
                    .Where(v => !string.Equals(v.Estado, EstadosVentaTurno.Anulada, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(v => v.FechaHora)
                    .FirstOrDefault();

                var preciosVentaPorServicio = new Dictionary<int, Queue<decimal>>();
                if (venta?.Detalles != null)
                {
                    foreach (var vd in venta.Detalles)
                    {
                        if (!preciosVentaPorServicio.TryGetValue(vd.IdServicio, out var cola))
                        {
                            cola = new Queue<decimal>();
                            preciosVentaPorServicio[vd.IdServicio] = cola;
                        }
                        cola.Enqueue(vd.PrecioServicio);
                    }
                }

                var detallesTurno = (t.Detalles ?? Enumerable.Empty<TurnoDetalles>()).ToList();
                var solicitados = new List<ClienteServicioHistorialVm>(detallesTurno.Count);
                foreach (var d in detallesTurno)
                {
                    decimal precioMostrar = d.Servicio?.Precio ?? 0m;
                    bool esHistorico = false;
                    if (preciosVentaPorServicio.TryGetValue(d.Id_Servicio, out var cola) && cola.Count > 0)
                    {
                        precioMostrar = cola.Dequeue();
                        esHistorico = true;
                    }

                    var pelNombre = d.Peluquero?.Usuario != null
                        ? $"{d.Peluquero.Usuario.Nombre} {d.Peluquero.Usuario.Apellido}".Trim()
                        : $"Peluquero #{d.Id_Peluquero}";

                    solicitados.Add(new ClienteServicioHistorialVm
                    {
                        IdServicio = d.Id_Servicio,
                        NombreServicio = d.Servicio?.Nombre ?? $"Servicio #{d.Id_Servicio}",
                        NombrePeluquero = pelNombre,
                        PrecioAplicado = precioMostrar,
                        DuracionMinutos = d.Servicio?.Duracion ?? 0,
                        EsPrecioHistoricoVenta = esHistorico
                    });
                }

                // Solo se consideran realizados cuando el turno fue efectivamente concluido (nunca Cancelado/Ausente/Pendiente).
                var realizados = new List<ClienteServicioHistorialVm>();
                if (esConcluido)
                {
                    if (venta?.Detalles != null && venta.Detalles.Count > 0)
                    {
                        foreach (var vd in venta.Detalles)
                        {
                            var matchDet = detallesTurno.FirstOrDefault(d => d.Id_Servicio == vd.IdServicio);
                            var pelNombre = matchDet?.Peluquero?.Usuario != null
                                ? $"{matchDet.Peluquero.Usuario.Nombre} {matchDet.Peluquero.Usuario.Apellido}".Trim()
                                : string.Empty;

                            realizados.Add(new ClienteServicioHistorialVm
                            {
                                IdServicio = vd.IdServicio,
                                NombreServicio = vd.Servicio?.Nombre ?? matchDet?.Servicio?.Nombre ?? $"Servicio #{vd.IdServicio}",
                                NombrePeluquero = pelNombre,
                                PrecioAplicado = vd.PrecioServicio,
                                DuracionMinutos = vd.Servicio?.Duracion ?? matchDet?.Servicio?.Duracion ?? 0,
                                EsPrecioHistoricoVenta = true
                            });
                        }
                    }
                    else
                    {
                        realizados.AddRange(solicitados);
                    }
                }

                var peluquerosResumen = string.Join(", ", solicitados
                    .Select(s => s.NombrePeluquero)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct());

                historialVm.Add(new ClienteTurnoHistorialItemVm
                {
                    IdTurno = t.Id_Turno,
                    Fecha = t.Fecha,
                    HoraInicio = t.Hora_Inicio,
                    HoraFin = t.Hora_Fin,
                    FechaHoraInicioLocal = t.Fecha.ToDateTime(t.Hora_Inicio),
                    FechaHoraFinLocal = t.Fecha.ToDateTime(t.Hora_Fin),
                    Estado = estadoNorm,
                    EsConcluido = esConcluido,
                    EsPendiente = esPendiente,
                    EsCanceladoOAusente = esCanceladoOAusente,
                    EstaVencidoSinResolver = esPendiente && t.Fecha.ToDateTime(t.Hora_Fin) < ahoraLocal,
                    Observacion = t.Observacion,
                    PeluquerosResumen = peluquerosResumen,
                    ServiciosSolicitados = solicitados,
                    ServiciosRealizados = realizados,
                    TieneVentaRegistrada = venta != null,
                    ComprobanteVenta = venta?.Comprobante,
                    SubtotalVenta = venta?.Subtotal ?? 0m,
                    DescuentoVenta = venta?.Descuento ?? 0m,
                    MontoVentaHistorico = venta?.Total ?? 0m
                });
            }

            var promosVm = clientePromos.Select(cp => new ClientePromocionResumenVm
            {
                IdClientePromocion = cp.IdClientePromocion,
                IdPromocion = cp.IdPromocion,
                NombrePromocion = cp.Promocion?.Nombre ?? $"Promoción #{cp.IdPromocion}",
                Descripcion = cp.Promocion?.Descripcion,
                TipoDescuento = cp.Promocion?.TipoDescuento ?? string.Empty,
                ValorDescuento = cp.Promocion?.Valor ?? 0m,
                FechaInicio = cp.Promocion?.FechaInicio ?? cp.FechaAsignacion,
                FechaFin = cp.Promocion?.FechaFin ?? cp.FechaAsignacion,
                EstadoAsignacion = cp.Estado,
                EstadoPromocion = cp.Promocion?.Estado ?? string.Empty,
                AnioBeneficio = cp.AnioBeneficio,
                FechaAsignacion = cp.FechaAsignacion,
                IdTurnoAplicado = cp.IdTurno
            }).ToList();

            var u = cliente.Usuario;
            var tieneWeb = TieneCredencialesWeb(u);
            var esIdent = !string.IsNullOrWhiteSpace(u.Dni) || !string.IsNullOrWhiteSpace(u.Telefono);
            var bloqueoSeguridadActivo = tieneWeb && u.LockoutEnabled && u.LockoutEnd.HasValue && u.LockoutEnd.Value > ahoraUtc;

            var vm = new ClienteDetalleVm
            {
                IdCliente = cliente.Id,
                IdUsuario = u.Id,
                Nombre = u.Nombre,
                Apellido = u.Apellido,
                NombreCompleto = $"{u.Nombre} {u.Apellido}".Trim(),
                Dni = u.Dni,
                Telefono = u.Telefono,
                Email = u.Email,
                FechaNacimiento = cliente.FechaNacimiento,
                FotoPerfil = u.FotoPerfil,
                Estado = u.Estado,
                TieneCuentaWeb = tieneWeb,
                TieneBloqueoSeguridadActivo = bloqueoSeguridadActivo,
                TipoAccesoEtiqueta = ObtenerEtiquetaAcceso(tieneWeb, esIdent),
                NivelIdentificacionEtiqueta = ObtenerEtiquetaIdentificacion(u.Dni, u.Telefono),
                TurnosConcluidos = turnosConcluidosList.Count,
                TurnosPendientes = turnosPendientesList.Count,
                UltimaVisitaConcluida = ultimaVisitaConcluida,
                TotalVentasRegistradas = totalVentasRegistradas,
                PromocionesDisponibles = promocionesDisponibles,
                EstadoTurnoFiltro = filtroEstado,
                PaginaHistorial = paginaHistorial,
                TamPaginaHistorial = tamPaginaHistorial,
                TotalTurnosCliente = turnos.Count,
                TotalTurnosFiltrados = totalFiltrados,
                TotalPaginasHistorial = totalPaginasHist,
                HistorialTurnos = historialVm,
                PromocionesAsociadas = promosVm,
                TurnosPendientesBloqueantes = turnosBloqueantes
            };

            if (registrarAuditoria && idUsuarioAdmin.HasValue && idUsuarioAdmin.Value > 0)
            {
                await _auditoriaService.RegistrarAsync(
                    idUsuarioAdmin.Value,
                    "ConsultaDetalleCliente",
                    "Cliente",
                    ResultadosAuditoria.Exito,
                    $"Consulta administrativa de detalles del cliente #{cliente.Id} ({vm.NombreCompleto}).");
            }

            return vm;
        }

        // ------------------------------------------------------------------
        // Verificación de coincidencias de teléfono (no bloqueante, requiere confirmación)
        // ------------------------------------------------------------------
        public async Task<List<ClienteTelefonoCoincidenciaVm>> VerificarCoincidenciasTelefonoAsync(
            string? telefonoRaw,
            int? excluirIdCliente = null)
        {
            var telDigits = SoloDigitos(telefonoRaw);
            if (telDigits.Length < 6)
                return new List<ClienteTelefonoCoincidenciaVm>();

            var candidatos = await _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                .Where(c => c.Usuario != null &&
                            c.Usuario.Telefono != null &&
                            c.Usuario.Telefono != "" &&
                            (!excluirIdCliente.HasValue || c.Id != excluirIdCliente.Value))
                .ToListAsync();

            return candidatos
                .Where(c => SoloDigitos(c.Usuario!.Telefono) == telDigits)
                .Select(c => new ClienteTelefonoCoincidenciaVm
                {
                    IdCliente = c.Id,
                    NombreCompleto = $"{c.Usuario!.Nombre} {c.Usuario.Apellido}".Trim(),
                    Dni = c.Usuario.Dni,
                    Telefono = c.Usuario.Telefono,
                    Estado = c.Usuario.Estado
                })
                .ToList();
        }

        // ------------------------------------------------------------------
        // Preparación de edición y validación de datos comunes
        // ------------------------------------------------------------------
        public async Task<ClienteEditarPaginaVm?> PrepararEdicionAsync(int idCliente)
        {
            if (idCliente <= 0)
                return null;

            var cliente = await _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.Id == idCliente);

            if (cliente?.Usuario == null)
                return null;

            var u = cliente.Usuario;
            var tieneWeb = TieneCredencialesWeb(u);

            return new ClienteEditarPaginaVm
            {
                Formulario = new ClienteEditarDto
                {
                    Id = cliente.Id,
                    Nombre = u.Nombre,
                    Apellido = u.Apellido,
                    Dni = u.Dni,
                    Telefono = u.Telefono,
                    Email = u.Email,
                    FechaNacimiento = cliente.FechaNacimiento
                },
                TieneCuentaWeb = tieneWeb,
                Estado = u.Estado,
                EmailCuentaWeb = tieneWeb ? u.Email : null,
                NombreOriginal = u.Nombre,
                ApellidoOriginal = u.Apellido,
                DniOriginal = u.Dni,
                TelefonoOriginal = u.Telefono,
                EmailOriginal = u.Email,
                FechaNacimientoOriginal = cliente.FechaNacimiento
            };
        }

        private async Task<(bool Ok, string? Error, string? Campo)> ValidarDatosClienteAsync(
            string? nombreRaw,
            string? apellidoRaw,
            string? dniRaw,
            string? telefonoRaw,
            string? emailRaw,
            DateOnly? fechaNacimiento,
            bool validarEmail,
            int? excluirIdCliente,
            int? excluirIdUsuario)
        {
            var nombre = NormalizarTexto(nombreRaw);
            var apellido = NormalizarTexto(apellidoRaw);
            var dni = NormalizarDni(dniRaw);
            var telefono = TrimOrNull(telefonoRaw);
            var telDigits = SoloDigitos(telefono);
            var email = NormalizarEmail(emailRaw);

            if (string.IsNullOrEmpty(nombre))
                return (false, "El nombre del cliente es obligatorio.", nameof(ClienteCrearDto.Nombre));
            if (nombre.Length > 100)
                return (false, "El nombre del cliente no puede superar los 100 caracteres.", nameof(ClienteCrearDto.Nombre));

            if (string.IsNullOrEmpty(apellido))
                return (false, "El apellido del cliente es obligatorio.", nameof(ClienteCrearDto.Apellido));
            if (apellido.Length > 100)
                return (false, "El apellido del cliente no puede superar los 100 caracteres.", nameof(ClienteCrearDto.Apellido));

            if (!string.IsNullOrEmpty(dni))
            {
                if (dni.Length < 6 || dni.Length > 20 || !Regex.IsMatch(dni, @"^[A-Z0-9]+$"))
                    return (false, "El DNI ingresado no tiene un formato válido (entre 6 y 20 caracteres alfanuméricos sin espacios).", nameof(ClienteCrearDto.Dni));

                var todosConDni = await _context.Clientes
                    .AsNoTracking()
                    .Include(c => c.Usuario)
                    .Where(c => c.Usuario != null &&
                                c.Usuario.Dni != null &&
                                c.Usuario.Dni != "" &&
                                (!excluirIdCliente.HasValue || c.Id != excluirIdCliente.Value))
                    .Select(c => new { c.Id, c.Usuario!.Dni, c.Usuario.Estado })
                    .ToListAsync();

                var dupDni = todosConDni.FirstOrDefault(x =>
                    string.Equals(NormalizarDni(x.Dni), dni, StringComparison.OrdinalIgnoreCase));

                if (dupDni != null)
                {
                    var estadoTexto = string.Equals(dupDni.Estado, EstadosRegistro.Inactivo, StringComparison.OrdinalIgnoreCase)
                        ? " (se encuentra inactivo y puede reactivarse)"
                        : string.Empty;
                    return (false, $"El DNI ingresado ya se encuentra registrado en el cliente #{dupDni.Id}{estadoTexto}.", nameof(ClienteCrearDto.Dni));
                }
            }

            if (!string.IsNullOrEmpty(telefono))
            {
                if (telefono.Length > 30 || telDigits.Length < 6 || !Regex.IsMatch(telefono, @"^[\d\s\+\-\(\)]+$"))
                    return (false, "El teléfono ingresado no tiene un formato válido (al menos 6 dígitos y solo números, espacios o + - ( )).", nameof(ClienteCrearDto.Telefono));
            }

            if (validarEmail && !string.IsNullOrEmpty(email))
            {
                if (email.Length > 254 || !EsEmailValido(email))
                    return (false, "El correo electrónico ingresado no tiene un formato válido.", nameof(ClienteCrearDto.Email));

                var emailUpper = email.ToUpperInvariant();
                var emailExiste = await _context.Usuarios
                    .AsNoTracking()
                    .AnyAsync(u =>
                        (!excluirIdUsuario.HasValue || u.Id != excluirIdUsuario.Value) &&
                        (u.NormalizedEmail == emailUpper ||
                         u.NormalizedUserName == emailUpper ||
                         (u.Email != null && u.Email.ToLower() == email)));

                if (emailExiste)
                    return (false, "El correo electrónico ingresado ya está asociado a otro usuario del sistema.", nameof(ClienteCrearDto.Email));
            }

            if (fechaNacimiento.HasValue)
            {
                var hoy = HoySalonLocal();
                if (fechaNacimiento.Value > hoy)
                    return (false, "La fecha de nacimiento no puede ser futura.", nameof(ClienteCrearDto.FechaNacimiento));
                if (fechaNacimiento.Value < new DateOnly(1900, 1, 1))
                    return (false, "La fecha de nacimiento debe ser igual o posterior al año 1900.", nameof(ClienteCrearDto.FechaNacimiento));
            }

            return (true, null, null);
        }

        // ------------------------------------------------------------------
        // Alta administrativa de cliente presencial (sin credenciales web)
        // ------------------------------------------------------------------
        public async Task<ClienteOperacionResult<Cliente>> CrearAdministrativoAsync(
            ClienteCrearDto dto,
            int idUsuarioAdmin)
        {
            if (dto == null)
                return ClienteOperacionResult<Cliente>.Fail("Los datos del cliente son obligatorios.");

            var val = await ValidarDatosClienteAsync(
                dto.Nombre,
                dto.Apellido,
                dto.Dni,
                dto.Telefono,
                dto.Email,
                dto.FechaNacimiento,
                validarEmail: true,
                excluirIdCliente: null,
                excluirIdUsuario: null);

            if (!val.Ok)
                return ClienteOperacionResult<Cliente>.Fail(val.Error!, val.Campo);

            var nombre = NormalizarTexto(dto.Nombre);
            var apellido = NormalizarTexto(dto.Apellido);
            var dniNorm = NormalizarDni(dto.Dni);
            var telefonoNorm = TrimOrNull(dto.Telefono);
            var emailNorm = NormalizarEmail(dto.Email);

            if (!string.IsNullOrEmpty(telefonoNorm) && !dto.ConfirmarTelefonoCompartido)
            {
                var coincidenciasTel = await VerificarCoincidenciasTelefonoAsync(telefonoNorm);
                if (coincidenciasTel.Count > 0)
                {
                    return ClienteOperacionResult<Cliente>.WarnTelefono(
                        "El teléfono ingresado ya figura en otro cliente registrado. Confirmá si deseás compartir este número telefónico o modificá el dato.",
                        coincidenciasTel);
                }
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Revalidar unicidad de DNI dentro de la transacción
                if (!string.IsNullOrEmpty(dniNorm))
                {
                    var dupDni = await _context.Clientes
                        .AsNoTracking()
                        .Include(c => c.Usuario)
                        .Where(c => c.Usuario != null && c.Usuario.Dni != null && c.Usuario.Dni != "")
                        .Select(c => new { c.Id, c.Usuario!.Dni })
                        .ToListAsync();

                    if (dupDni.Any(x => string.Equals(NormalizarDni(x.Dni), dniNorm, StringComparison.OrdinalIgnoreCase)))
                    {
                        await tx.RollbackAsync();
                        return ClienteOperacionResult<Cliente>.Fail("El DNI ingresado ya se encuentra registrado en otro cliente.", nameof(ClienteCrearDto.Dni));
                    }
                }

                var rolCliente = await _rolService.ObtenerOCrearAsync(NombresRol.Cliente, "Clientes del salón");

                // Cliente presencial: sin contraseña ni acceso al portal web
                var nuevoUsuario = new Usuario
                {
                    Nombre = nombre,
                    Apellido = apellido,
                    Dni = string.IsNullOrEmpty(dniNorm) ? null : dniNorm,
                    Telefono = telefonoNorm,
                    Email = string.IsNullOrEmpty(emailNorm) ? null : emailNorm,
                    NormalizedEmail = string.IsNullOrEmpty(emailNorm) ? null : emailNorm.ToUpperInvariant(),
                    UserName = null,
                    NormalizedUserName = null,
                    PasswordHash = null,
                    IdRol = rolCliente.Id,
                    Estado = EstadosRegistro.Activo,
                    EmailConfirmed = false,
                    LockoutEnabled = true,
                    LockoutEnd = DateTimeOffset.MaxValue,
                    SecurityStamp = Guid.NewGuid().ToString(),
                    ConcurrencyStamp = Guid.NewGuid().ToString()
                };

                var nuevoCliente = new Cliente
                {
                    Usuario = nuevoUsuario,
                    FechaNacimiento = dto.FechaNacimiento
                };

                _context.Clientes.Add(nuevoCliente);
                await _context.SaveChangesAsync();

                _auditoriaService.AgregarSinGuardar(
                    idUsuarioAdmin,
                    "AltaCliente",
                    "Cliente",
                    ResultadosAuditoria.Exito,
                    $"Alta administrativa del cliente #{nuevoCliente.Id} ({nombre} {apellido}). Acceso: Presencial sin credenciales web.");

                _cuentaAuditoriaService.AgregarEventoSinGuardar(
                    idUsuarioAdmin,
                    AccionesAuditoriaCuenta.AltaClientePresencial,
                    new EventoCicloVidaCuentaPayload
                    {
                        IdUsuarioAfectado = nuevoUsuario.Id,
                        IdClienteAfectado = nuevoCliente.Id,
                        EstadoAnterior = null,
                        EstadoNuevo = EstadosRegistro.Activo,
                        Motivo = "Alta administrativa de cliente presencial sin credenciales web",
                        Origen = "Administracion"
                    });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ClienteOperacionResult<Cliente>.Ok(
                    nuevoCliente,
                    $"Cliente {nombre} {apellido} registrado correctamente (presencial sin acceso web).");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                return ClienteOperacionResult<Cliente>.Fail("No se pudo registrar el cliente por un error de persistencia. Verificá que DNI y correo no estén duplicados.");
            }
        }

        // ------------------------------------------------------------------
        // Modificación administrativa (preserva ID, historial, cuenta web e Identity)
        // ------------------------------------------------------------------
        public async Task<ClienteOperacionResult<Cliente>> ModificarAdministrativoAsync(
            ClienteEditarDto dto,
            int idUsuarioAdmin)
        {
            if (dto == null || dto.Id <= 0)
                return ClienteOperacionResult<Cliente>.Fail("El identificador del cliente no es válido.");

            var clienteMeta = await _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.Id == dto.Id);

            if (clienteMeta?.Usuario == null)
                return ClienteOperacionResult<Cliente>.Fail("El cliente seleccionado no existe.");

            var tieneCuentaWeb = TieneCredencialesWeb(clienteMeta.Usuario);

            var val = await ValidarDatosClienteAsync(
                dto.Nombre,
                dto.Apellido,
                dto.Dni,
                dto.Telefono,
                tieneCuentaWeb ? clienteMeta.Usuario.Email : dto.Email,
                dto.FechaNacimiento,
                validarEmail: !tieneCuentaWeb,
                excluirIdCliente: clienteMeta.Id,
                excluirIdUsuario: clienteMeta.IdUsuario);

            if (!val.Ok)
                return ClienteOperacionResult<Cliente>.Fail(val.Error!, val.Campo);

            var nombre = NormalizarTexto(dto.Nombre);
            var apellido = NormalizarTexto(dto.Apellido);
            var dniNorm = NormalizarDni(dto.Dni);
            var telefonoNorm = TrimOrNull(dto.Telefono);
            var emailNorm = tieneCuentaWeb ? NormalizarEmail(clienteMeta.Usuario.Email) : NormalizarEmail(dto.Email);

            var telefonoCambio = !string.Equals(SoloDigitos(clienteMeta.Usuario.Telefono), SoloDigitos(telefonoNorm), StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(telefonoNorm) && telefonoCambio && !dto.ConfirmarTelefonoCompartido)
            {
                var coincidenciasTel = await VerificarCoincidenciasTelefonoAsync(telefonoNorm, clienteMeta.Id);
                if (coincidenciasTel.Count > 0)
                {
                    return ClienteOperacionResult<Cliente>.WarnTelefono(
                        "El teléfono modificado coincide con otro cliente registrado. Confirmá si deseás compartir el número telefónico.",
                        coincidenciasTel);
                }
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLockClienteEnTransaccionAsync(dto.Id);

                var cliente = await _context.Clientes
                    .Include(c => c.Usuario)
                    .FirstOrDefaultAsync(c => c.Id == dto.Id);

                if (cliente?.Usuario == null)
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<Cliente>.Fail("El cliente seleccionado no existe.");
                }

                var u = cliente.Usuario;
                var cambios = new List<string>();

                if (!string.Equals(u.Nombre, nombre, StringComparison.Ordinal))
                    cambios.Add($"Nombre: '{u.Nombre}' -> '{nombre}'");
                if (!string.Equals(u.Apellido, apellido, StringComparison.Ordinal))
                    cambios.Add($"Apellido: '{u.Apellido}' -> '{apellido}'");

                var dniNuevo = string.IsNullOrEmpty(dniNorm) ? null : dniNorm;
                if (!string.Equals(u.Dni ?? string.Empty, dniNuevo ?? string.Empty, StringComparison.Ordinal))
                    cambios.Add($"DNI: '{u.Dni ?? "Sin asignar"}' -> '{dniNuevo ?? "Sin asignar"}'");

                if (!string.Equals(u.Telefono ?? string.Empty, telefonoNorm ?? string.Empty, StringComparison.Ordinal))
                    cambios.Add($"Teléfono: '{u.Telefono ?? "Sin asignar"}' -> '{telefonoNorm ?? "Sin asignar"}'");

                if (!TieneCredencialesWeb(u))
                {
                    var emailNuevo = string.IsNullOrEmpty(emailNorm) ? null : emailNorm;
                    if (!string.Equals(u.Email ?? string.Empty, emailNuevo ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                        cambios.Add($"Email contacto: '{u.Email ?? "Sin asignar"}' -> '{emailNuevo ?? "Sin asignar"}'");

                    u.Email = emailNuevo;
                    u.NormalizedEmail = emailNuevo?.ToUpperInvariant();
                }

                if (cliente.FechaNacimiento != dto.FechaNacimiento)
                    cambios.Add($"Fecha nacimiento: '{cliente.FechaNacimiento?.ToString("dd/MM/yyyy") ?? "Sin asignar"}' -> '{dto.FechaNacimiento?.ToString("dd/MM/yyyy") ?? "Sin asignar"}'");

                u.Nombre = nombre;
                u.Apellido = apellido;
                u.Dni = dniNuevo;
                u.Telefono = telefonoNorm;
                cliente.FechaNacimiento = dto.FechaNacimiento;

                var detalleCambios = cambios.Count > 0 ? string.Join("; ", cambios) : "Sin modificaciones de valores.";
                _auditoriaService.AgregarSinGuardar(
                    idUsuarioAdmin,
                    "ModificacionCliente",
                    "Cliente",
                    ResultadosAuditoria.Exito,
                    $"Modificación administrativa del cliente #{cliente.Id} ({nombre} {apellido}). {detalleCambios}");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ClienteOperacionResult<Cliente>.Ok(
                    cliente,
                    $"Los datos de {nombre} {apellido} se actualizaron correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                return ClienteOperacionResult<Cliente>.Fail("No se pudieron guardar los cambios del cliente. Verificá los datos e intentá nuevamente.");
            }
        }

        // ------------------------------------------------------------------
        // Resumen y baja lógica de cliente (RN-CLI-3, RN-CLI-4, RN-CLI-6)
        // ------------------------------------------------------------------
        public async Task<ClienteBajaResumenVm?> ObtenerResumenBajaAsync(int idCliente)
        {
            if (idCliente <= 0)
                return null;

            var cliente = await _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.Id == idCliente);

            if (cliente?.Usuario == null)
                return null;

            var ahoraLocal = AhoraSalonLocal();
            var estadosActivosTurno = EstadosTurno.Activos;

            var pendientes = await _context.Turnos
                .AsNoTracking()
                .Where(t => t.IdCliente == idCliente && estadosActivosTurno.Contains(t.Estado))
                .Include(t => t.Detalles!)
                    .ThenInclude(d => d.Servicio)
                .OrderBy(t => t.Fecha)
                .ThenBy(t => t.Hora_Inicio)
                .ToListAsync();

            var bloqueantes = pendientes.Select(t => new ClienteTurnoBloqueanteVm
            {
                IdTurno = t.Id_Turno,
                Fecha = t.Fecha,
                HoraInicio = t.Hora_Inicio,
                HoraFin = t.Hora_Fin,
                Estado = t.Estado,
                EstaVencidoSinResolver = t.Fecha.ToDateTime(t.Hora_Fin) < ahoraLocal,
                ResumenServicios = string.Join(", ", (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                    .Select(d => d.Servicio?.Nombre)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .Distinct())
            }).ToList();

            var u = cliente.Usuario;
            return new ClienteBajaResumenVm
            {
                IdCliente = cliente.Id,
                NombreCompleto = $"{u.Nombre} {u.Apellido}".Trim(),
                Dni = u.Dni,
                Telefono = u.Telefono,
                Email = u.Email,
                Estado = u.Estado,
                TieneCuentaWeb = TieneCredencialesWeb(u),
                TurnosPendientesBloqueantes = bloqueantes
            };
        }

        public async Task<ClienteOperacionResult<ClienteBajaResumenVm>> DarDeBajaAdministrativoAsync(
            int idCliente,
            int idUsuarioAdmin)
        {
            if (idCliente <= 0)
                return ClienteOperacionResult<ClienteBajaResumenVm>.Fail("El identificador del cliente no es válido.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                // Lock compartido con TurnoService para evitar reserva concurrente durante la baja
                await AdquirirLockClienteEnTransaccionAsync(idCliente);

                var cliente = await _context.Clientes
                    .Include(c => c.Usuario)
                    .FirstOrDefaultAsync(c => c.Id == idCliente);

                if (cliente?.Usuario == null)
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<ClienteBajaResumenVm>.Fail("El cliente seleccionado no existe.");
                }

                if (string.Equals(cliente.Usuario.Estado, EstadosRegistro.Inactivo, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<ClienteBajaResumenVm>.Fail("El cliente ya se encuentra inactivo.");
                }

                var ahoraLocal = AhoraSalonLocal();
                var estadosActivosTurno = EstadosTurno.Activos;

                // Se verifican TODOS los turnos pendientes sin resolver, incluyendo vencidos pasados (RN-CLI-3)
                var pendientes = await _context.Turnos
                    .AsNoTracking()
                    .Where(t => t.IdCliente == idCliente && estadosActivosTurno.Contains(t.Estado))
                    .Include(t => t.Detalles!)
                        .ThenInclude(d => d.Servicio)
                    .OrderBy(t => t.Fecha)
                    .ThenBy(t => t.Hora_Inicio)
                    .ToListAsync();

                if (pendientes.Count > 0)
                {
                    var bloqueantes = pendientes.Select(t => new ClienteTurnoBloqueanteVm
                    {
                        IdTurno = t.Id_Turno,
                        Fecha = t.Fecha,
                        HoraInicio = t.Hora_Inicio,
                        HoraFin = t.Hora_Fin,
                        Estado = t.Estado,
                        EstaVencidoSinResolver = t.Fecha.ToDateTime(t.Hora_Fin) < ahoraLocal,
                        ResumenServicios = string.Join(", ", (t.Detalles ?? Enumerable.Empty<TurnoDetalles>())
                            .Select(d => d.Servicio?.Nombre)
                            .Where(n => !string.IsNullOrWhiteSpace(n))
                            .Distinct())
                    }).ToList();

                    await tx.RollbackAsync();
                    return ClienteOperacionResult<ClienteBajaResumenVm>.BlockBaja(
                        $"No se puede dar de baja al cliente porque posee {bloqueantes.Count} turno(s) pendiente(s) sin resolver. Debés concluir, cancelar o marcar ausencia en esos turnos primero.",
                        bloqueantes);
                }

                var u = cliente.Usuario;
                var tieneWeb = TieneCredencialesWeb(u);
                u.Estado = EstadosRegistro.Inactivo;

                // Para cuentas web: rotar SecurityStamp invalida sesiones activas sin alterar LockoutEnd independiente de Identity
                if (tieneWeb)
                {
                    u.SecurityStamp = Guid.NewGuid().ToString();
                    u.ConcurrencyStamp = Guid.NewGuid().ToString();
                }

                var nombreCompleto = $"{u.Nombre} {u.Apellido}".Trim();
                _auditoriaService.AgregarSinGuardar(
                    idUsuarioAdmin,
                    "BajaLogicaCliente",
                    "Cliente",
                    ResultadosAuditoria.Exito,
                    $"Baja lógica administrativa del cliente #{cliente.Id} ({nombreCompleto}). Estado actualizado a Inactivo.");

                _cuentaAuditoriaService.AgregarEventoSinGuardar(
                    idUsuarioAdmin,
                    AccionesAuditoriaCuenta.BajaClienteAdministrativa,
                    new EventoCicloVidaCuentaPayload
                    {
                        IdUsuarioAfectado = u.Id,
                        IdClienteAfectado = cliente.Id,
                        EstadoAnterior = EstadosRegistro.Activo,
                        EstadoNuevo = EstadosRegistro.Inactivo,
                        Motivo = "Baja lógica administrativa de cliente",
                        Origen = "Administracion"
                    });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var resumen = new ClienteBajaResumenVm
                {
                    IdCliente = cliente.Id,
                    NombreCompleto = nombreCompleto,
                    Dni = u.Dni,
                    Telefono = u.Telefono,
                    Email = u.Email,
                    Estado = u.Estado,
                    TieneCuentaWeb = tieneWeb
                };

                return ClienteOperacionResult<ClienteBajaResumenVm>.Ok(
                    resumen,
                    $"El cliente {nombreCompleto} fue dado de baja lógicamente. Su historial se conserva intacto.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                return ClienteOperacionResult<ClienteBajaResumenVm>.Fail("No se pudo completar la baja lógica del cliente.");
            }
        }

        // ------------------------------------------------------------------
        // Habilitación / reactivación de cliente inactivo (RN-CLI-5)
        // ------------------------------------------------------------------
        public async Task<ClienteOperacionResult<Cliente>> ReactivarAdministrativoAsync(
            int idCliente,
            int idUsuarioAdmin)
        {
            if (idCliente <= 0)
                return ClienteOperacionResult<Cliente>.Fail("El identificador del cliente no es válido.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLockClienteEnTransaccionAsync(idCliente);

                var cliente = await _context.Clientes
                    .Include(c => c.Usuario)
                    .FirstOrDefaultAsync(c => c.Id == idCliente);

                if (cliente?.Usuario == null)
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<Cliente>.Fail("El cliente seleccionado no existe.");
                }

                var u = cliente.Usuario;
                if (string.Equals(u.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<Cliente>.Fail("El cliente ya se encuentra activo en el sistema.");
                }

                u.Estado = EstadosRegistro.Activo;

                // Presencial: garantizar que continúe sin credenciales ni acceso al portal web
                if (!TieneCredencialesWeb(u))
                {
                    u.UserName = null;
                    u.NormalizedUserName = null;
                    u.PasswordHash = null;
                    u.LockoutEnabled = true;
                    u.LockoutEnd = DateTimeOffset.MaxValue;
                }
                // Si tiene cuenta web: se restaura Estado = Activo pero se respeta cualquier LockoutEnd independiente de Identity.

                var nombreCompleto = $"{u.Nombre} {u.Apellido}".Trim();
                _auditoriaService.AgregarSinGuardar(
                    idUsuarioAdmin,
                    "ReactivacionCliente",
                    "Cliente",
                    ResultadosAuditoria.Exito,
                    $"Reactivación administrativa del cliente #{cliente.Id} ({nombreCompleto}). Estado actualizado a Activo.");

                _cuentaAuditoriaService.AgregarEventoSinGuardar(
                    idUsuarioAdmin,
                    AccionesAuditoriaCuenta.ReactivacionClienteAdministrativa,
                    new EventoCicloVidaCuentaPayload
                    {
                        IdUsuarioAfectado = u.Id,
                        IdClienteAfectado = cliente.Id,
                        EstadoAnterior = EstadosRegistro.Inactivo,
                        EstadoNuevo = EstadosRegistro.Activo,
                        Motivo = "Reactivación administrativa de cliente",
                        Origen = "Administracion"
                    });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ClienteOperacionResult<Cliente>.Ok(
                    cliente,
                    $"El cliente {nombreCompleto} fue reactivado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                return ClienteOperacionResult<Cliente>.Fail("No se pudo reactivar al cliente.");
            }
        }

        // ------------------------------------------------------------------
        // Métodos compartidos con Turnos y compatibilidad existente
        // ------------------------------------------------------------------
        public async Task<List<Cliente>> ObtenerTodosAsync()
        {
            return await _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                .Where(c => c.Usuario != null && c.Usuario.Estado == EstadosRegistro.Activo)
                .OrderBy(c => c.Usuario!.Apellido)
                .ThenBy(c => c.Usuario!.Nombre)
                .ToListAsync();
        }

        public async Task<List<Cliente>> BuscarClientesAsync(string? termino, int maxResultados = 20)
        {
            if (maxResultados <= 0) maxResultados = 20;

            var query = _context.Clientes
                .AsNoTracking()
                .Include(c => c.Usuario)
                .Where(c => c.Usuario != null && c.Usuario.Estado == EstadosRegistro.Activo);

            if (string.IsNullOrWhiteSpace(termino))
            {
                return await query
                    .OrderBy(c => c.Usuario!.Apellido)
                    .ThenBy(c => c.Usuario!.Nombre)
                    .Take(maxResultados)
                    .ToListAsync();
            }

            var termLower = NormalizarTexto(termino).ToLowerInvariant();
            var termDni = NormalizarDni(termino).ToLowerInvariant();
            var termDigitos = SoloDigitos(termino);

            var candidatos = await query
                .OrderBy(c => c.Usuario!.Apellido)
                .ThenBy(c => c.Usuario!.Nombre)
                .ToListAsync();

            return candidatos
                .Where(c =>
                {
                    var u = c.Usuario!;
                    var nombre = u.Nombre.ToLowerInvariant();
                    var apellido = u.Apellido.ToLowerInvariant();
                    var completo = $"{nombre} {apellido}";
                    var dniNorm = NormalizarDni(u.Dni).ToLowerInvariant();
                    var telRaw = (u.Telefono ?? string.Empty).ToLowerInvariant();
                    var telDigitos = SoloDigitos(u.Telefono);

                    return nombre.Contains(termLower)
                        || apellido.Contains(termLower)
                        || completo.Contains(termLower)
                        || (!string.IsNullOrEmpty(termDni) && !string.IsNullOrEmpty(dniNorm) && dniNorm.Contains(termDni))
                        || (!string.IsNullOrEmpty(telRaw) && telRaw.Contains(termLower))
                        || (termDigitos.Length >= 4 && telDigitos.Contains(termDigitos));
                })
                .Take(maxResultados)
                .ToList();
        }

        /// <summary>
        /// Busca un cliente existente de forma inequívoca (por ID, DNI o teléfono único con al menos 6 dígitos)
        /// o crea un registro Cliente + Usuario mínimo sin credenciales de acceso para atenciones presenciales/espontáneas.
        /// Nunca identifica automáticamente por coincidencia de nombre y apellido únicamente,
        /// ni permite crear un registro duplicado para sortear una baja lógica previa.
        /// Debe invocarse dentro de una transacción abierta.
        /// </summary>
        public async Task<ServiceResult<Cliente>> IdentificarOCrearClienteEnTransaccionAsync(
            int? idClienteExistente,
            string? nombreRaw,
            string? apellidoRaw,
            string? telefonoRaw,
            string? dniRaw)
        {
            if (idClienteExistente.HasValue && idClienteExistente.Value > 0)
            {
                await AdquirirLockClienteEnTransaccionAsync(idClienteExistente.Value);

                var existente = await _context.Clientes
                    .Include(c => c.Usuario)
                    .FirstOrDefaultAsync(c => c.Id == idClienteExistente.Value);

                if (existente?.Usuario == null)
                    return ServiceResult<Cliente>.Fail("El cliente seleccionado no existe.");

                await _context.Entry(existente.Usuario).ReloadAsync();

                if (!string.Equals(existente.Usuario.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                    return ServiceResult<Cliente>.Fail("El cliente seleccionado se encuentra inactivo. Reactívelo desde Gestión de Clientes para asignarle un turno.");

                return ServiceResult<Cliente>.Ok(existente, "Cliente identificado.");
            }

            var nombre = NormalizarTexto(nombreRaw);
            var apellido = NormalizarTexto(apellidoRaw);
            var dniNorm = NormalizarDni(dniRaw);
            var telefonoNorm = TrimOrNull(telefonoRaw);
            var telDigitos = SoloDigitos(telefonoNorm);

            if (string.IsNullOrEmpty(nombre))
                return ServiceResult<Cliente>.Fail("El nombre del cliente es obligatorio.", "ClienteNombre");
            if (nombre.Length > 100)
                return ServiceResult<Cliente>.Fail("El nombre del cliente no puede superar los 100 caracteres.", "ClienteNombre");

            if (string.IsNullOrEmpty(apellido))
                return ServiceResult<Cliente>.Fail("El apellido del cliente es obligatorio.", "ClienteApellido");
            if (apellido.Length > 100)
                return ServiceResult<Cliente>.Fail("El apellido del cliente no puede superar los 100 caracteres.", "ClienteApellido");

            if (!string.IsNullOrEmpty(dniNorm))
            {
                if (dniNorm.Length > 20)
                    return ServiceResult<Cliente>.Fail("El DNI del cliente no puede superar los 20 caracteres.", "ClienteDni");

                // Evaluar tanto activos como inactivos para impedir duplicados que evadan la baja lógica
                var todosConDni = await _context.Clientes
                    .Include(c => c.Usuario)
                    .Where(c => c.Usuario != null &&
                                c.Usuario.Dni != null &&
                                c.Usuario.Dni != "")
                    .ToListAsync();

                var matchesDni = todosConDni
                    .Where(c => string.Equals(NormalizarDni(c.Usuario!.Dni), dniNorm, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (matchesDni.Count >= 1)
                {
                    var cli = matchesDni[0];
                    await AdquirirLockClienteEnTransaccionAsync(cli.Id);
                    await _context.Entry(cli.Usuario!).ReloadAsync();

                    if (!string.Equals(cli.Usuario!.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                    {
                        return ServiceResult<Cliente>.Fail(
                            "El DNI ingresado corresponde a un cliente inactivo. Reactívelo desde Gestión de Clientes en lugar de registrar un duplicado.",
                            "ClienteDni");
                    }

                    if (string.IsNullOrWhiteSpace(cli.Usuario.Telefono) && !string.IsNullOrWhiteSpace(telefonoNorm))
                        cli.Usuario.Telefono = telefonoNorm.Length <= 30 ? telefonoNorm : telefonoNorm[..30];

                    return ServiceResult<Cliente>.Ok(cli, "Cliente existente identificado por DNI.");
                }
            }

            if (!string.IsNullOrEmpty(telefonoNorm))
            {
                if (telefonoNorm.Length > 30)
                    return ServiceResult<Cliente>.Fail("El teléfono del cliente no puede superar los 30 caracteres.", "ClienteTelefono");

                if (!Regex.IsMatch(telefonoNorm, @"^[\d\s\+\-\(\)]+$"))
                    return ServiceResult<Cliente>.Fail("El teléfono del cliente contiene caracteres inválidos.", "ClienteTelefono");

                if (telDigitos.Length >= 6)
                {
                    var todosConTel = await _context.Clientes
                        .Include(c => c.Usuario)
                        .Where(c => c.Usuario != null &&
                                    c.Usuario.Telefono != null &&
                                    c.Usuario.Telefono != "")
                        .ToListAsync();

                    var matchesTelActivos = todosConTel
                        .Where(c => string.Equals(c.Usuario!.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase) &&
                                    SoloDigitos(c.Usuario.Telefono) == telDigitos)
                        .ToList();

                    if (matchesTelActivos.Count == 1)
                    {
                        var cli = matchesTelActivos[0];
                        await AdquirirLockClienteEnTransaccionAsync(cli.Id);
                        await _context.Entry(cli.Usuario!).ReloadAsync();

                        if (!string.Equals(cli.Usuario!.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                        {
                            return ServiceResult<Cliente>.Fail(
                                "El cliente asociado a ese teléfono se encuentra inactivo. Reactívelo desde Gestión de Clientes para asignarle un turno.",
                                "ClienteTelefono");
                        }

                        var dniExistenteCli = NormalizarDni(cli.Usuario.Dni);
                        if (!string.IsNullOrEmpty(dniNorm) &&
                            !string.IsNullOrEmpty(dniExistenteCli) &&
                            !string.Equals(dniExistenteCli, dniNorm, StringComparison.OrdinalIgnoreCase))
                        {
                            return ServiceResult<Cliente>.Fail(
                                "El teléfono ingresado pertenece a un cliente con otro DNI registrado. Verificá los datos o seleccioná el cliente correcto.",
                                "ClienteDni");
                        }

                        if (string.IsNullOrEmpty(dniExistenteCli) && !string.IsNullOrEmpty(dniNorm))
                            cli.Usuario.Dni = dniNorm;

                        return ServiceResult<Cliente>.Ok(cli, "Cliente existente identificado por teléfono.");
                    }

                    // Impedir evadir baja lógica por teléfono si coincide mismo nombre y apellido con un inactivo
                    if (matchesTelActivos.Count == 0 && string.IsNullOrEmpty(dniNorm))
                    {
                        var inactivoCoincidente = todosConTel.FirstOrDefault(c =>
                            !string.Equals(c.Usuario!.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase) &&
                            SoloDigitos(c.Usuario.Telefono) == telDigitos &&
                            string.Equals(NormalizarTexto(c.Usuario.Nombre), nombre, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(NormalizarTexto(c.Usuario.Apellido), apellido, StringComparison.OrdinalIgnoreCase));

                        if (inactivoCoincidente != null)
                        {
                            return ServiceResult<Cliente>.Fail(
                                "Los datos coinciden con un cliente inactivo. Reactívelo desde Gestión de Clientes para continuar.",
                                "ClienteTelefono");
                        }
                    }
                }
            }

            var rol = await _rolService.ObtenerOCrearAsync(NombresRol.Cliente, "Clientes del salón");
            var nuevoUsuario = new Usuario
            {
                Nombre = nombre,
                Apellido = apellido,
                Dni = string.IsNullOrEmpty(dniNorm) ? null : dniNorm,
                Telefono = telefonoNorm,
                Email = null,
                NormalizedEmail = null,
                UserName = null,
                NormalizedUserName = null,
                PasswordHash = null,
                IdRol = rol.Id,
                Estado = EstadosRegistro.Activo,
                EmailConfirmed = false,
                LockoutEnabled = true,
                LockoutEnd = DateTimeOffset.MaxValue,
                SecurityStamp = Guid.NewGuid().ToString(),
                ConcurrencyStamp = Guid.NewGuid().ToString()
            };

            var nuevoCliente = new Cliente
            {
                Usuario = nuevoUsuario
            };

            _context.Clientes.Add(nuevoCliente);
            await _context.SaveChangesAsync();

            return ServiceResult<Cliente>.Ok(nuevoCliente, "Cliente presencial registrado sin credenciales web.");
        }

        public async Task<Cliente?> ObtenerPorIdAsync(int id)
        {
            return await _context.Clientes
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.Id == id);
        }

        public async Task CrearAsync(Cliente cliente)
        {
            var usuario = cliente.Usuario ??= new Usuario();
            var rol = await _rolService.ObtenerOCrearAsync(NombresRol.Cliente, "Clientes del salón");

            usuario.IdRol = rol.Id;
            usuario.Estado = EstadosRegistro.Activo;
            usuario.SecurityStamp = Guid.NewGuid().ToString();
            usuario.ConcurrencyStamp = Guid.NewGuid().ToString();
            usuario.NormalizedEmail = usuario.Email?.ToUpperInvariant();
            usuario.LockoutEnabled = true;
            usuario.LockoutEnd = DateTimeOffset.MaxValue;

            _context.Clientes.Add(cliente);
            await _context.SaveChangesAsync();
        }

        public async Task ActualizarAsync(Cliente cliente)
        {
            var existente = await _context.Clientes
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.Id == cliente.Id);
            if (existente?.Usuario == null)
                throw new DbUpdateConcurrencyException("El cliente no existe.");

            existente.Usuario.Nombre = NormalizarTexto(cliente.Nombre);
            existente.Usuario.Apellido = NormalizarTexto(cliente.Apellido);
            existente.Usuario.Dni = string.IsNullOrEmpty(NormalizarDni(cliente.DNI)) ? null : NormalizarDni(cliente.DNI);
            existente.Usuario.Telefono = TrimOrNull(cliente.Telefono);
            existente.FechaNacimiento = cliente.FechaNacimiento;

            if (!TieneCredencialesWeb(existente.Usuario))
            {
                var emailNorm = NormalizarEmail(cliente.Email);
                existente.Usuario.Email = string.IsNullOrEmpty(emailNorm) ? null : emailNorm;
                existente.Usuario.NormalizedEmail = existente.Usuario.Email?.ToUpperInvariant();
            }

            await _context.SaveChangesAsync();
        }

        public async Task EliminarAsync(int id)
        {
            var cliente = await _context.Clientes.Include(c => c.Usuario).FirstOrDefaultAsync(c => c.Id == id);
            if (cliente?.Usuario != null)
            {
                cliente.Usuario.Estado = EstadosRegistro.Inactivo;
                if (TieneCredencialesWeb(cliente.Usuario))
                {
                    cliente.Usuario.SecurityStamp = Guid.NewGuid().ToString();
                    cliente.Usuario.ConcurrencyStamp = Guid.NewGuid().ToString();
                }
                await _context.SaveChangesAsync();
            }
        }

        public async Task<bool> ExisteAsync(int id)
        {
            return await _context.Clientes.AnyAsync(e => e.Id == id);
        }

        // ------------------------------------------------------------------
        // Vinculación verificada administrativamente de cliente presencial a cuenta web (RN-AC-05)
        // ------------------------------------------------------------------
        public async Task<ClienteOperacionResult<Cliente>> VincularCuentaWebAClientePresencialAsync(
            int idCliente,
            string email,
            string password,
            int idUsuarioAdmin,
            bool marcarCorreoConfirmado = true)
        {
            if (idCliente <= 0)
                return ClienteOperacionResult<Cliente>.Fail("El identificador del cliente no es válido.");

            if (_userManager == null)
                return ClienteOperacionResult<Cliente>.Fail("UserManager no está disponible para vincular credenciales Identity.");

            var emailNorm = NormalizarEmail(email);
            if (string.IsNullOrEmpty(emailNorm) || !new EmailAddressAttribute().IsValid(emailNorm))
                return ClienteOperacionResult<Cliente>.Fail("Ingresá un correo electrónico válido.", nameof(email));

            if (string.IsNullOrEmpty(password))
                return ClienteOperacionResult<Cliente>.Fail("Ingresá una contraseña inicial válida.", nameof(password));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await AdquirirLockClienteEnTransaccionAsync(idCliente);

                var cliente = await _context.Clientes
                    .Include(c => c.Usuario)
                        .ThenInclude(u => u!.Rol)
                    .FirstOrDefaultAsync(c => c.Id == idCliente);

                if (cliente?.Usuario == null)
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<Cliente>.Fail("El cliente seleccionado no existe.");
                }

                var u = cliente.Usuario;
                if (!string.Equals(u.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<Cliente>.Fail("No se puede vincular una cuenta web a un cliente inactivo.");
                }

                if (TieneCredencialesWeb(u))
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<Cliente>.Fail("El cliente ya posee credenciales web vinculadas.");
                }

                var rolNombre = u.Rol?.Name;
                if (!string.IsNullOrEmpty(rolNombre) && !string.Equals(rolNombre, NombresRol.Cliente, StringComparison.OrdinalIgnoreCase))
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<Cliente>.Fail("No está permitido vincular perfiles que pertenezcan a otro rol.");
                }

                var emailUpper = emailNorm.ToUpperInvariant();
                var emailEnUso = await _context.Usuarios
                    .AsNoTracking()
                    .AnyAsync(x => x.Id != u.Id && (x.NormalizedEmail == emailUpper || x.NormalizedUserName == emailUpper));
                if (emailEnUso)
                {
                    await tx.RollbackAsync();
                    return ClienteOperacionResult<Cliente>.Fail("El correo electrónico ya se encuentra asociado a otro usuario.");
                }

                var rolCliente = await _rolService.ObtenerOCrearAsync(NombresRol.Cliente, "Clientes del salón");
                u.IdRol = rolCliente.Id;
                u.Email = emailNorm;
                u.NormalizedEmail = emailUpper;
                u.UserName = emailNorm;
                u.NormalizedUserName = emailUpper;
                u.EmailConfirmed = marcarCorreoConfirmado;
                u.LockoutEnabled = true;
                u.LockoutEnd = null;
                u.SecurityStamp = Guid.NewGuid().ToString();
                u.ConcurrencyStamp = Guid.NewGuid().ToString();

                foreach (var validator in _userManager.PasswordValidators)
                {
                    var pVal = await validator.ValidateAsync(_userManager, u, password);
                    if (!pVal.Succeeded)
                    {
                        await tx.RollbackAsync();
                        return ClienteOperacionResult<Cliente>.Fail(string.Join(" ", pVal.Errors.Select(e => e.Description)));
                    }
                }

                u.PasswordHash = _userManager.PasswordHasher.HashPassword(u, password);

                var yaTieneIdentityRol = await _context.UserRoles
                    .AnyAsync(ur => ur.UserId == u.Id && ur.RoleId == rolCliente.Id);
                if (!yaTieneIdentityRol)
                {
                    _context.UserRoles.Add(new IdentityUserRole<int>
                    {
                        UserId = u.Id,
                        RoleId = rolCliente.Id
                    });
                }

                _cuentaAuditoriaService.AgregarEventoSinGuardar(
                    idUsuarioAdmin,
                    AccionesAuditoriaCuenta.VinculacionClientePresencial,
                    new EventoCicloVidaCuentaPayload
                    {
                        IdUsuarioAfectado = u.Id,
                        IdClienteAfectado = cliente.Id,
                        EstadoAnterior = u.Estado,
                        EstadoNuevo = u.Estado,
                        Motivo = "Vinculación administrativa verificada de perfil presencial a cuenta web",
                        Origen = "Administracion"
                    });

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ClienteOperacionResult<Cliente>.Ok(
                    cliente,
                    $"Cuenta web vinculada correctamente al cliente #{cliente.Id} preservando su historial.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ClienteOperacionResult<Cliente>.Fail("No se pudo vincular la cuenta web al cliente presencial.");
            }
        }
    }
}

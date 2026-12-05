using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    /// <summary>
    /// Lógica de negocio para la administración de Promociones (PromoServicio) y reglas reutilizables
    /// de elegibilidad, vigencia por fecha de prestación, combos obligatorios y cálculo de descuentos.
    /// </summary>
    public class PromocionService
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditoriaService _auditoriaService;

        public PromocionService(ApplicationDbContext context, AuditoriaService auditoriaService)
        {
            _context = context;
            _auditoriaService = auditoriaService;
        }

        private static string NormalizarTexto(string? texto)
        {
            if (string.IsNullOrWhiteSpace(texto))
                return string.Empty;

            return Regex.Replace(texto.Trim(), @"\s+", " ");
        }

        private static string? TrimOrNull(string? texto) =>
            string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        private static int? NormalizarUsuarioAuditoria(int? idUsuario) =>
            idUsuario is > 0 ? idUsuario : null;

        private static string? NormalizarEstado(string? estado)
        {
            if (string.IsNullOrWhiteSpace(estado))
                return EstadosRegistro.Activo;

            var t = estado.Trim();
            if (string.Equals(t, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
                return EstadosRegistro.Activo;
            if (string.Equals(t, EstadosRegistro.Inactivo, StringComparison.OrdinalIgnoreCase))
                return EstadosRegistro.Inactivo;

            return null;
        }

        // ==================================================================
        // 1. ADMINISTRACIÓN DE PROMOCIONES (CRUD + CONSULTAS + AUDITORÍA)
        // ==================================================================
        public async Task<PromocionListadoVm> ObtenerPromocionesAsync(PromocionFiltroDto filtro)
        {
            var pagina = filtro.Pagina < 1 ? 1 : filtro.Pagina;
            var tamPagina = filtro.CantidadPorPagina < 1 ? 10 : filtro.CantidadPorPagina;
            var estado = string.IsNullOrWhiteSpace(filtro.Estado) ? EstadosRegistro.Activo : filtro.Estado.Trim();
            var hoy = DateOnly.FromDateTime(DateTime.Today);

            var query = _context.Promociones.AsNoTracking().AsQueryable();

            if (!string.Equals(estado, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                var estadoLower = estado.ToLowerInvariant();
                query = query.Where(p => p.Estado.ToLower() == estadoLower);
            }

            var tipoNorm = TiposDescuentoPromocion.Normalizar(filtro.TipoDescuento);
            if (!string.IsNullOrWhiteSpace(tipoNorm))
            {
                query = query.Where(p => p.TipoDescuento == tipoNorm);
            }

            if (filtro.SoloVigentes)
            {
                query = query.Where(p =>
                    p.Estado == EstadosRegistro.Activo &&
                    p.FechaInicio <= hoy &&
                    p.FechaFin >= hoy);
            }

            if (!string.IsNullOrWhiteSpace(filtro.Search))
            {
                var term = NormalizarTexto(filtro.Search).ToLowerInvariant();
                var esId = int.TryParse(filtro.Search.Trim(), out var idBuscado);
                query = query.Where(p =>
                    (esId && p.Id_Promocion == idBuscado) ||
                    p.Nombre.ToLower().Contains(term) ||
                    (p.Descripcion != null && p.Descripcion.ToLower().Contains(term)) ||
                    p.PromoServicios!.Any(ps => ps.Servicio!.Nombre.ToLower().Contains(term)));
            }

            var totalCount = await query.CountAsync();
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)tamPagina);
            if (pagina > totalPages) pagina = totalPages;

            var proyectadas = await query
                .OrderByDescending(p => p.Estado == EstadosRegistro.Activo)
                .ThenBy(p => p.Nombre)
                .ThenBy(p => p.Id_Promocion)
                .Skip((pagina - 1) * tamPagina)
                .Take(tamPagina)
                .Select(p => new
                {
                    p.Id_Promocion,
                    p.Nombre,
                    p.Descripcion,
                    p.TipoDescuento,
                    p.Valor,
                    p.FechaInicio,
                    p.FechaFin,
                    p.Estado,
                    Servicios = p.PromoServicios!
                        .OrderBy(ps => ps.Servicio!.Nombre)
                        .Select(ps => new ServicioSolicitadoDto
                        {
                            IdServicio = ps.IdServicio,
                            Nombre = ps.Servicio!.Nombre,
                            Precio = ps.Servicio.Precio
                        })
                        .ToList()
                })
                .ToListAsync();

            var items = proyectadas.Select(p =>
            {
                var calc = CalcularDescuento(p.TipoDescuento, p.Valor, p.Servicios, p.Servicios);
                return new PromocionItemVm
                {
                    IdPromocion = p.Id_Promocion,
                    Nombre = p.Nombre,
                    Descripcion = p.Descripcion,
                    TipoDescuento = p.TipoDescuento,
                    Valor = p.Valor,
                    FechaInicio = p.FechaInicio,
                    FechaFin = p.FechaFin,
                    Estado = p.Estado,
                    EstaVigenteHoy = p.Estado == EstadosRegistro.Activo && p.FechaInicio <= hoy && p.FechaFin >= hoy,
                    CantidadServicios = p.Servicios.Count,
                    BasePromocionable = calc.BasePromocionable,
                    DescuentoEstimadoCombo = calc.EsValido ? calc.ImporteDescuento : 0m,
                    ImporteFinalCombo = calc.EsValido ? calc.ImporteFinal : calc.SubtotalGeneral,
                    NombresServicios = p.Servicios.Select(s => s.Nombre).ToList()
                };
            }).ToList();

            var totalActivas = await _context.Promociones.AsNoTracking().CountAsync(p => p.Estado == EstadosRegistro.Activo);
            var totalInactivas = await _context.Promociones.AsNoTracking().CountAsync(p => p.Estado != EstadosRegistro.Activo);
            var totalVigentesHoy = await _context.Promociones.AsNoTracking()
                .CountAsync(p => p.Estado == EstadosRegistro.Activo && p.FechaInicio <= hoy && p.FechaFin >= hoy);

            return new PromocionListadoVm
            {
                Items = items,
                Filtro = new PromocionFiltroDto
                {
                    Search = filtro.Search,
                    Estado = estado,
                    TipoDescuento = tipoNorm,
                    SoloVigentes = filtro.SoloVigentes,
                    Pagina = pagina,
                    CantidadPorPagina = tamPagina
                },
                TotalCount = totalCount,
                TotalPages = totalPages,
                TotalActivas = totalActivas,
                TotalInactivas = totalInactivas,
                TotalVigentesHoy = totalVigentesHoy
            };
        }

        public async Task<PromocionDetalleVm?> ObtenerPromocionPorIdAsync(int idPromocion)
        {
            if (idPromocion <= 0)
                return null;

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var raw = await _context.Promociones
                .AsNoTracking()
                .Where(p => p.Id_Promocion == idPromocion)
                .Select(p => new
                {
                    p.Id_Promocion,
                    p.Nombre,
                    p.Descripcion,
                    p.TipoDescuento,
                    p.Valor,
                    p.FechaInicio,
                    p.FechaFin,
                    p.Estado,
                    Servicios = p.PromoServicios!
                        .OrderBy(ps => ps.Servicio!.Nombre)
                        .Select(ps => new PromocionServicioResumenVm
                        {
                            IdServicio = ps.IdServicio,
                            Nombre = ps.Servicio!.Nombre,
                            Precio = ps.Servicio.Precio,
                            Duracion = ps.Servicio.Duracion,
                            Estado = ps.Servicio.Estado
                        })
                        .ToList(),
                    CantidadAsignaciones = p.ClientePromociones!.Count(),
                    TieneConsumidasOTurno = p.ClientePromociones!.Any(cp =>
                        cp.IdTurno != null || cp.Estado == EstadosClientePromocion.Utilizada)
                })
                .FirstOrDefaultAsync();

            if (raw == null)
                return null;

            var solicitados = raw.Servicios.Select(s => new ServicioSolicitadoDto
            {
                IdServicio = s.IdServicio,
                Nombre = s.Nombre,
                Precio = s.Precio
            }).ToList();
            var calc = CalcularDescuento(raw.TipoDescuento, raw.Valor, solicitados, solicitados);

            return new PromocionDetalleVm
            {
                IdPromocion = raw.Id_Promocion,
                Nombre = raw.Nombre,
                Descripcion = raw.Descripcion,
                TipoDescuento = raw.TipoDescuento,
                Valor = raw.Valor,
                FechaInicio = raw.FechaInicio,
                FechaFin = raw.FechaFin,
                Estado = raw.Estado,
                EstaVigenteHoy = raw.Estado == EstadosRegistro.Activo && raw.FechaInicio <= hoy && raw.FechaFin >= hoy,
                Servicios = raw.Servicios,
                BasePromocionable = calc.BasePromocionable,
                DescuentoEstimadoCombo = calc.EsValido ? calc.ImporteDescuento : 0m,
                ImporteFinalCombo = calc.EsValido ? calc.ImporteFinal : calc.SubtotalGeneral,
                CantidadAsignacionesClientes = raw.CantidadAsignaciones,
                TieneAsignacionesConTurnoOConsumidas = raw.TieneConsumidasOTurno
            };
        }

        public async Task<bool> ExisteNombreAsync(string nombre, int idExcluir = 0)
        {
            var nombreNorm = NormalizarTexto(nombre).ToLowerInvariant();
            if (string.IsNullOrEmpty(nombreNorm)) return false;

            var existentes = await _context.Promociones
                .AsNoTracking()
                .Where(p => p.Id_Promocion != idExcluir)
                .Select(p => p.Nombre)
                .ToListAsync();

            return existentes.Any(n => NormalizarTexto(n).ToLowerInvariant() == nombreNorm);
        }

        private async Task<(ServiceResult? Error, string Nombre, string? Descripcion, string TipoDescuento, decimal Valor, string Estado, List<int> ServiciosUnicos)>
            ValidarDatosPromocionAsync(
                string? nombreRaw,
                string? descripcionRaw,
                string? tipoDescuentoRaw,
                decimal valor,
                DateOnly fechaInicio,
                DateOnly fechaFin,
                string? estadoRaw,
                IEnumerable<int>? serviciosIdsRaw,
                int idExcluir = 0)
        {
            var nombre = NormalizarTexto(nombreRaw);
            var descripcion = TrimOrNull(descripcionRaw);
            var tipoDescuento = TiposDescuentoPromocion.Normalizar(tipoDescuentoRaw);
            var estado = NormalizarEstado(estadoRaw);

            if (string.IsNullOrEmpty(nombre))
                return (ServiceResult.Fail("El nombre de la promoción es obligatorio.", "Nombre"), nombre, descripcion, string.Empty, valor, string.Empty, new());

            if (nombre.Length > 150)
                return (ServiceResult.Fail("El nombre de la promoción no puede superar los 150 caracteres.", "Nombre"), nombre, descripcion, string.Empty, valor, string.Empty, new());

            if (descripcion != null && descripcion.Length > 1000)
                return (ServiceResult.Fail("La descripción no puede superar los 1000 caracteres.", "Descripcion"), nombre, descripcion, string.Empty, valor, string.Empty, new());

            if (tipoDescuento == null)
                return (ServiceResult.Fail("El tipo de descuento no es válido. Solo se admiten descuentos Porcentual o MontoFijo.", "TipoDescuento"), nombre, descripcion, string.Empty, valor, string.Empty, new());

            if (estado == null)
                return (ServiceResult.Fail("El estado indicado no es válido (valores permitidos: Activo o Inactivo).", "Estado"), nombre, descripcion, tipoDescuento, valor, string.Empty, new());

            if (fechaInicio == default || fechaFin == default)
                return (ServiceResult.Fail("Las fechas de inicio y finalización son obligatorias."), nombre, descripcion, tipoDescuento, valor, estado, new());

            if (fechaFin < fechaInicio)
                return (ServiceResult.Fail("La fecha de finalización no puede ser anterior a la fecha de inicio.", "FechaFin"), nombre, descripcion, tipoDescuento, valor, estado, new());

            if (await ExisteNombreAsync(nombre, idExcluir))
                return (ServiceResult.Fail($"Ya existe una promoción con el nombre '{nombre}'.", "Nombre"), nombre, descripcion, tipoDescuento, valor, estado, new());

            var listaBruta = (serviciosIdsRaw ?? Enumerable.Empty<int>()).ToList();
            if (listaBruta.Count == 0)
                return (ServiceResult.Fail("Debe seleccionar al menos un servicio obligatorio para la promoción.", "ServiciosIds"), nombre, descripcion, tipoDescuento, valor, estado, new());

            if (listaBruta.Any(id => id <= 0))
                return (ServiceResult.Fail("Se incluyó un identificador de servicio inválido.", "ServiciosIds"), nombre, descripcion, tipoDescuento, valor, estado, new());

            var serviciosUnicos = listaBruta.Distinct().ToList();
            var yaAsociados = new HashSet<int>();
            if (idExcluir > 0)
            {
                var previos = await _context.PromoServicios
                    .AsNoTracking()
                    .Where(ps => ps.IdPromocion == idExcluir)
                    .Select(ps => ps.IdServicio)
                    .ToListAsync();
                yaAsociados = previos.ToHashSet();
            }

            var serviciosDb = await _context.Servicios
                .AsNoTracking()
                .Where(s => serviciosUnicos.Contains(s.Id_servicio))
                .Select(s => new { s.Id_servicio, s.Nombre, s.Precio, s.Estado })
                .ToListAsync();

            if (serviciosDb.Count != serviciosUnicos.Count)
                return (ServiceResult.Fail("Uno o más servicios seleccionados no existen.", "ServiciosIds"), nombre, descripcion, tipoDescuento, valor, estado, new());

            foreach (var srv in serviciosDb)
            {
                if (srv.Precio <= 0m)
                    return (ServiceResult.Fail($"El servicio '{srv.Nombre}' debe tener un precio vigente mayor a 0.", "ServiciosIds"), nombre, descripcion, tipoDescuento, valor, estado, new());

                var requiereActivo = !yaAsociados.Contains(srv.Id_servicio) || estado == EstadosRegistro.Activo;
                if (requiereActivo && srv.Estado != EstadosRegistro.Activo)
                    return (ServiceResult.Fail($"El servicio '{srv.Nombre}' no está activo.", "ServiciosIds"), nombre, descripcion, tipoDescuento, valor, estado, new());
            }

            var solicitados = serviciosDb.Select(s => new ServicioSolicitadoDto
            {
                IdServicio = s.Id_servicio,
                Nombre = s.Nombre,
                Precio = s.Precio
            }).ToList();

            var calculoValidacion = CalcularDescuento(tipoDescuento, valor, solicitados, solicitados);
            if (!calculoValidacion.EsValido)
                return (ServiceResult.Fail(calculoValidacion.MotivoError ?? "El descuento configurado es inválido.", "Valor"), nombre, descripcion, tipoDescuento, valor, estado, new());

            return (null, nombre, descripcion, tipoDescuento, Math.Round(valor, 2, MidpointRounding.AwayFromZero), estado, serviciosUnicos);
        }

        public async Task<ServiceResult<Promocion>> CrearPromocionAsync(PromocionCrearDto dto, int? idUsuario = null)
        {
            var valid = await ValidarDatosPromocionAsync(
                dto.Nombre,
                dto.Descripcion,
                dto.TipoDescuento,
                dto.Valor,
                dto.FechaInicio,
                dto.FechaFin,
                dto.Estado,
                dto.ServiciosIds);

            if (valid.Error != null)
                return ServiceResult<Promocion>.Fail(valid.Error.Message);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var promo = new Promocion
                {
                    Nombre = valid.Nombre,
                    Descripcion = valid.Descripcion,
                    TipoDescuento = valid.TipoDescuento,
                    Valor = valid.Valor,
                    FechaInicio = dto.FechaInicio,
                    FechaFin = dto.FechaFin,
                    Estado = valid.Estado
                };

                _context.Promociones.Add(promo);
                await _context.SaveChangesAsync();

                foreach (var idServicio in valid.ServiciosUnicos)
                {
                    _context.PromoServicios.Add(new PromoServicio
                    {
                        IdPromocion = promo.Id_Promocion,
                        IdServicio = idServicio
                    });
                }

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Alta",
                    "Promocion",
                    ResultadosAuditoria.Exito,
                    $"Alta de promoción #{promo.Id_Promocion}: '{promo.Nombre}' ({promo.TipoDescuento}: {promo.Valor:N2}, Vigencia: {promo.FechaInicio:yyyy-MM-dd} a {promo.FechaFin:yyyy-MM-dd}, Servicios: {valid.ServiciosUnicos.Count}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Promocion>.Ok(promo, "Promoción creada correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Promocion>.Fail("No se pudo crear la promoción. Verifique los datos e intente nuevamente.");
            }
        }

        public async Task<ServiceResult<Promocion>> ModificarPromocionAsync(PromocionEditarDto dto, int? idUsuario = null)
        {
            if (dto.IdPromocion <= 0)
                return ServiceResult<Promocion>.Fail("Identificador de promoción inválido.");

            var existente = await _context.Promociones
                .FirstOrDefaultAsync(p => p.Id_Promocion == dto.IdPromocion);
            if (existente == null)
                return ServiceResult<Promocion>.Fail("La promoción indicada no existe.");

            var valid = await ValidarDatosPromocionAsync(
                dto.Nombre,
                dto.Descripcion,
                dto.TipoDescuento,
                dto.Valor,
                dto.FechaInicio,
                dto.FechaFin,
                dto.Estado,
                dto.ServiciosIds,
                dto.IdPromocion);

            if (valid.Error != null)
                return ServiceResult<Promocion>.Fail(valid.Error.Message);

            var relacionesActuales = await _context.PromoServicios
                .Where(ps => ps.IdPromocion == existente.Id_Promocion)
                .ToListAsync();

            var tieneAsignacionesHistoricas = await _context.ClientePromociones
                .AsNoTracking()
                .AnyAsync(cp => cp.IdPromocion == existente.Id_Promocion &&
                                (cp.IdTurno != null || cp.Estado == EstadosClientePromocion.Utilizada));

            if (tieneAsignacionesHistoricas)
            {
                var idsActuales = relacionesActuales.Select(ps => ps.IdServicio).OrderBy(x => x).ToList();
                var idsNuevosOrdenados = valid.ServiciosUnicos.OrderBy(x => x).ToList();
                var cambioCondiciones =
                    !string.Equals(existente.TipoDescuento, valid.TipoDescuento, StringComparison.Ordinal) ||
                    existente.Valor != valid.Valor ||
                    !idsActuales.SequenceEqual(idsNuevosOrdenados);

                if (cambioCondiciones)
                {
                    return ServiceResult<Promocion>.Fail(
                        "No se pueden alterar el tipo/valor de descuento ni los servicios de una promoción ya utilizada o vinculada a turnos.");
                }
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                existente.Nombre = valid.Nombre;
                existente.Descripcion = valid.Descripcion;
                existente.TipoDescuento = valid.TipoDescuento;
                existente.Valor = valid.Valor;
                existente.FechaInicio = dto.FechaInicio;
                existente.FechaFin = dto.FechaFin;
                existente.Estado = valid.Estado;

                var setActual = relacionesActuales.Select(ps => ps.IdServicio).ToHashSet();
                var setNuevo = valid.ServiciosUnicos.ToHashSet();

                var paraEliminar = relacionesActuales.Where(ps => !setNuevo.Contains(ps.IdServicio)).ToList();
                if (paraEliminar.Count > 0)
                    _context.PromoServicios.RemoveRange(paraEliminar);

                foreach (var idSrv in valid.ServiciosUnicos.Where(id => !setActual.Contains(id)))
                {
                    _context.PromoServicios.Add(new PromoServicio
                    {
                        IdPromocion = existente.Id_Promocion,
                        IdServicio = idSrv
                    });
                }

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Modificacion",
                    "Promocion",
                    ResultadosAuditoria.Exito,
                    $"Modificación de promoción #{existente.Id_Promocion}: '{existente.Nombre}' ({existente.TipoDescuento}: {existente.Valor:N2}, Estado: {existente.Estado}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Promocion>.Ok(existente, "Promoción actualizada correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Promocion>.Fail("No se pudo actualizar la promoción. Verifique los datos e intente nuevamente.");
            }
        }

        public async Task<ServiceResult> CambiarEstadoPromocionAsync(int idPromocion, string nuevoEstado, int? idUsuario = null)
        {
            if (idPromocion <= 0)
                return ServiceResult.Fail("Identificador de promoción inválido.");

            var estadoNorm = NormalizarEstado(nuevoEstado);
            if (estadoNorm == null || string.IsNullOrWhiteSpace(nuevoEstado))
                return ServiceResult.Fail("El estado indicado para la promoción no es válido.");

            var promo = await _context.Promociones
                .Include(p => p.PromoServicios!)
                .ThenInclude(ps => ps.Servicio)
                .FirstOrDefaultAsync(p => p.Id_Promocion == idPromocion);

            if (promo == null)
                return ServiceResult.Fail("La promoción indicada no existe.");

            if (estadoNorm == EstadosRegistro.Activo)
            {
                var servicios = (promo.PromoServicios ?? Enumerable.Empty<PromoServicio>())
                    .Where(ps => ps.Servicio != null)
                    .Select(ps => ps.Servicio!)
                    .ToList();

                if (servicios.Count == 0)
                    return ServiceResult.Fail("No se puede activar la promoción porque no posee servicios asociados.");

                if (servicios.Any(s => s.Estado != EstadosRegistro.Activo || s.Precio <= 0m))
                    return ServiceResult.Fail("No se puede activar la promoción porque incluye servicios inactivos o con precio inválido.");

                var solicitados = servicios.Select(s => new ServicioSolicitadoDto
                {
                    IdServicio = s.Id_servicio,
                    Nombre = s.Nombre,
                    Precio = s.Precio
                }).ToList();

                var calc = CalcularDescuento(promo.TipoDescuento, promo.Valor, solicitados, solicitados);
                if (!calc.EsValido)
                    return ServiceResult.Fail(calc.MotivoError ?? "No se puede activar la promoción por inconsistencia monetaria.");
            }

            if (string.Equals(promo.Estado, estadoNorm, StringComparison.Ordinal))
            {
                var yaTexto = estadoNorm == EstadosRegistro.Activo ? "activa" : "inactiva";
                return ServiceResult.Ok($"La promoción ya se encuentra {yaTexto}.");
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                promo.Estado = estadoNorm;
                var accion = estadoNorm == EstadosRegistro.Inactivo ? "Baja" : "Reactivacion";

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    accion,
                    "Promocion",
                    ResultadosAuditoria.Exito,
                    $"{accion} de promoción #{promo.Id_Promocion}: '{promo.Nombre}'.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var msg = estadoNorm == EstadosRegistro.Inactivo
                    ? "Promoción desactivada correctamente."
                    : "Promoción reactivada correctamente.";
                return ServiceResult.Ok(msg);
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo actualizar el estado de la promoción.");
            }
        }

        // ==================================================================
        // 2. REGLAS PURAS DE VALIDACIÓN Y CÁLCULO (REUTILIZABLES POR TURNOS/VENTAS)
        // ==================================================================
        public ResultadoValidacionCondicionVm ValidarVigencia(Promocion promocion, DateOnly fechaPrestacion)
        {
            if (!string.Equals(promocion.Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase))
            {
                return new ResultadoValidacionCondicionVm
                {
                    Codigo = "ESTADO_PROMOCION",
                    Descripcion = "La promoción debe estar en estado Activo",
                    Cumplida = false,
                    MotivoRechazo = "La promoción no se encuentra en estado Activo."
                };
            }

            if (fechaPrestacion < promocion.FechaInicio)
            {
                return new ResultadoValidacionCondicionVm
                {
                    Codigo = "VIGENCIA_FECHA_INICIO",
                    Descripcion = $"Vigencia desde {promocion.FechaInicio:dd/MM/yyyy} hasta {promocion.FechaFin:dd/MM/yyyy}",
                    Cumplida = false,
                    MotivoRechazo = $"La fecha de prestación ({fechaPrestacion:dd/MM/yyyy}) es anterior al inicio de vigencia ({promocion.FechaInicio:dd/MM/yyyy})."
                };
            }

            if (fechaPrestacion > promocion.FechaFin)
            {
                return new ResultadoValidacionCondicionVm
                {
                    Codigo = "VIGENCIA_FECHA_FIN",
                    Descripcion = $"Vigencia desde {promocion.FechaInicio:dd/MM/yyyy} hasta {promocion.FechaFin:dd/MM/yyyy}",
                    Cumplida = false,
                    MotivoRechazo = $"La fecha de prestación ({fechaPrestacion:dd/MM/yyyy}) es posterior al fin de vigencia ({promocion.FechaFin:dd/MM/yyyy})."
                };
            }

            return new ResultadoValidacionCondicionVm
            {
                Codigo = "VIGENCIA",
                Descripcion = $"Vigente en fecha de prestación ({fechaPrestacion:dd/MM/yyyy})",
                Cumplida = true
            };
        }

        public ResultadoValidacionCondicionVm ValidarDiasSemana(
            DateOnly fechaPrestacion,
            IReadOnlyCollection<DayOfWeek>? diasPermitidos)
        {
            if (diasPermitidos == null || diasPermitidos.Count == 0)
            {
                return new ResultadoValidacionCondicionVm
                {
                    Codigo = "DIAS_SEMANA",
                    Descripcion = "Sin restricción de día de semana",
                    Cumplida = true
                };
            }

            if (!diasPermitidos.Contains(fechaPrestacion.DayOfWeek))
            {
                return new ResultadoValidacionCondicionVm
                {
                    Codigo = "DIAS_SEMANA",
                    Descripcion = "Validación de día de semana de prestación",
                    Cumplida = false,
                    MotivoRechazo = "La promoción no aplica para el día de la semana correspondiente a la fecha de prestación."
                };
            }

            return new ResultadoValidacionCondicionVm
            {
                Codigo = "DIAS_SEMANA",
                Descripcion = "Día de la semana permitido",
                Cumplida = true
            };
        }

        public (ResultadoValidacionCondicionVm Condicion, List<ServicioSolicitadoDto> Beneficiados, List<ServicioSolicitadoDto> Excluidos)
            ValidarServiciosPromocion(
                IReadOnlyCollection<int> serviciosRequeridos,
                IReadOnlyCollection<ServicioSolicitadoDto> serviciosSolicitados)
        {
            var requeridosSet = serviciosRequeridos.Where(id => id > 0).Distinct().ToHashSet();
            if (requeridosSet.Count == 0)
            {
                return (
                    new ResultadoValidacionCondicionVm
                    {
                        Codigo = "COMBO_OBLIGATORIO",
                        Descripcion = "Servicios obligatorios de la promoción",
                        Cumplida = false,
                        MotivoRechazo = "La promoción no posee servicios asociados configurados."
                    },
                    new List<ServicioSolicitadoDto>(),
                    serviciosSolicitados.ToList());
            }

            var solicitadosIds = serviciosSolicitados.Select(s => s.IdServicio).ToHashSet();
            var beneficiados = serviciosSolicitados.Where(s => requeridosSet.Contains(s.IdServicio)).ToList();
            var excluidos = serviciosSolicitados.Where(s => !requeridosSet.Contains(s.IdServicio)).ToList();

            var faltantes = requeridosSet.Count(id => !solicitadosIds.Contains(id));
            if (faltantes > 0)
            {
                return (
                    new ResultadoValidacionCondicionVm
                    {
                        Codigo = "COMBO_OBLIGATORIO",
                        Descripcion = "Deben solicitarse todos los servicios asociados a la promoción",
                        Cumplida = false,
                        MotivoRechazo = "No se encuentran presentes todos los servicios obligatorios requeridos por la promoción."
                    },
                    beneficiados,
                    excluidos);
            }

            return (
                new ResultadoValidacionCondicionVm
                {
                    Codigo = "COMBO_OBLIGATORIO",
                    Descripcion = "Conjunto completo de servicios obligatorios presente",
                    Cumplida = true
                },
                beneficiados,
                excluidos);
        }

        public ResultadoCalculoDescuentoVm CalcularDescuento(
            string tipoDescuento,
            decimal valor,
            IReadOnlyCollection<ServicioSolicitadoDto> serviciosBeneficiados,
            IReadOnlyCollection<ServicioSolicitadoDto> todosServiciosSolicitados)
        {
            if (todosServiciosSolicitados.Any(s => s.Precio <= 0m))
            {
                return new ResultadoCalculoDescuentoVm
                {
                    EsValido = false,
                    MotivoError = "Todos los servicios deben poseer un precio estrictamente mayor a cero."
                };
            }

            var subtotalGeneral = Math.Round(
                todosServiciosSolicitados.Sum(s => s.Precio),
                2,
                MidpointRounding.AwayFromZero);

            var basePromocionable = Math.Round(
                serviciosBeneficiados.Sum(s => s.Precio),
                2,
                MidpointRounding.AwayFromZero);

            if (serviciosBeneficiados.Count == 0 || basePromocionable <= 0m)
            {
                return new ResultadoCalculoDescuentoVm
                {
                    EsValido = false,
                    SubtotalGeneral = subtotalGeneral,
                    BasePromocionable = basePromocionable,
                    ImporteFinal = subtotalGeneral,
                    MotivoError = "No existen servicios beneficiados con precio positivo."
                };
            }

            var tipoNorm = TiposDescuentoPromocion.Normalizar(tipoDescuento);
            if (tipoNorm == null)
            {
                return new ResultadoCalculoDescuentoVm
                {
                    EsValido = false,
                    SubtotalGeneral = subtotalGeneral,
                    BasePromocionable = basePromocionable,
                    ImporteFinal = subtotalGeneral,
                    MotivoError = $"El tipo de descuento '{tipoDescuento}' no está soportado."
                };
            }

            decimal importeDescuento;
            if (tipoNorm == TiposDescuentoPromocion.Porcentual)
            {
                if (valor <= 0m || valor > 100m)
                {
                    return new ResultadoCalculoDescuentoVm
                    {
                        EsValido = false,
                        SubtotalGeneral = subtotalGeneral,
                        BasePromocionable = basePromocionable,
                        ImporteFinal = subtotalGeneral,
                        MotivoError = "El porcentaje de descuento debe ser mayor a 0 % y no superar el 100 %."
                    };
                }

                importeDescuento = Math.Round(
                    basePromocionable * (valor / 100m),
                    2,
                    MidpointRounding.AwayFromZero);
            }
            else
            {
                if (valor <= 0m)
                {
                    return new ResultadoCalculoDescuentoVm
                    {
                        EsValido = false,
                        SubtotalGeneral = subtotalGeneral,
                        BasePromocionable = basePromocionable,
                        ImporteFinal = subtotalGeneral,
                        MotivoError = "El descuento de importe fijo debe ser mayor a 0."
                    };
                }

                if (valor > basePromocionable)
                {
                    return new ResultadoCalculoDescuentoVm
                    {
                        EsValido = false,
                        SubtotalGeneral = subtotalGeneral,
                        BasePromocionable = basePromocionable,
                        ImporteFinal = subtotalGeneral,
                        MotivoError = $"El descuento fijo (${valor:N2}) supera la base promocionable (${basePromocionable:N2}) y produciría un importe negativo."
                    };
                }

                importeDescuento = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
            }

            var importeFinal = Math.Round(subtotalGeneral - importeDescuento, 2, MidpointRounding.AwayFromZero);
            if (importeDescuento < 0m || importeFinal < 0m)
            {
                return new ResultadoCalculoDescuentoVm
                {
                    EsValido = false,
                    SubtotalGeneral = subtotalGeneral,
                    BasePromocionable = basePromocionable,
                    ImporteFinal = subtotalGeneral,
                    MotivoError = "El cálculo generó un importe final negativo."
                };
            }

            return new ResultadoCalculoDescuentoVm
            {
                EsValido = true,
                SubtotalGeneral = subtotalGeneral,
                BasePromocionable = basePromocionable,
                ImporteDescuento = importeDescuento,
                ImporteFinal = importeFinal,
                ServiciosBeneficiadosIds = serviciosBeneficiados.Select(s => s.IdServicio).ToList()
            };
        }

        public ResultadoEvaluacionPromocionVm ValidarCondicionesPromocion(
            Promocion promocion,
            IReadOnlyCollection<int> serviciosRequeridos,
            ContextoEvaluacionPromocionDto contexto,
            ClientePromocion? asignacionCliente = null)
        {
            var condiciones = new List<ResultadoValidacionCondicionVm>();
            var subtotal = Math.Round(
                contexto.ServiciosSolicitados.Sum(s => s.Precio),
                2,
                MidpointRounding.AwayFromZero);

            var condVigencia = ValidarVigencia(promocion, contexto.FechaPrestacion);
            condiciones.Add(condVigencia);

            var condDias = ValidarDiasSemana(contexto.FechaPrestacion, contexto.DiasSemanaPermitidos);
            if (contexto.DiasSemanaPermitidos != null && contexto.DiasSemanaPermitidos.Count > 0)
            {
                condiciones.Add(condDias);
            }

            var (condCombo, beneficiados, excluidos) = ValidarServiciosPromocion(serviciosRequeridos, contexto.ServiciosSolicitados);
            condiciones.Add(condCombo);

            int? idClientePromoDisponible = null;
            if (contexto.RequiereAsignacionCliente)
            {
                var asignacionValida =
                    contexto.IdCliente is > 0 &&
                    asignacionCliente != null &&
                    asignacionCliente.IdPromocion == promocion.Id_Promocion &&
                    asignacionCliente.IdCliente == contexto.IdCliente.Value &&
                    asignacionCliente.IdTurno == null &&
                    string.Equals(asignacionCliente.Estado, EstadosClientePromocion.Disponible, StringComparison.OrdinalIgnoreCase);

                if (asignacionValida)
                {
                    idClientePromoDisponible = asignacionCliente!.IdClientePromocion;
                    condiciones.Add(new ResultadoValidacionCondicionVm
                    {
                        Codigo = "CLIENTE_PROMOCION",
                        Descripcion = "Asignación individual disponible en ClientePromocion",
                        Cumplida = true
                    });
                }
                else
                {
                    condiciones.Add(new ResultadoValidacionCondicionVm
                    {
                        Codigo = "CLIENTE_PROMOCION",
                        Descripcion = "Asignación individual disponible en ClientePromocion",
                        Cumplida = false,
                        MotivoRechazo = "El cliente no posee una asignación disponible y no utilizada para esta promoción."
                    });
                }
            }

            var calculo = CalcularDescuento(
                promocion.TipoDescuento,
                promocion.Valor,
                beneficiados,
                contexto.ServiciosSolicitados);

            if (!calculo.EsValido)
            {
                condiciones.Add(new ResultadoValidacionCondicionVm
                {
                    Codigo = "VALIDACION_MONETARIA",
                    Descripcion = "Validación monetaria del descuento",
                    Cumplida = false,
                    MotivoRechazo = calculo.MotivoError
                });
            }
            else
            {
                condiciones.Add(new ResultadoValidacionCondicionVm
                {
                    Codigo = "VALIDACION_MONETARIA",
                    Descripcion = "Validación monetaria del descuento",
                    Cumplida = true
                });
            }

            var motivos = condiciones
                .Where(c => !c.Cumplida && !string.IsNullOrWhiteSpace(c.MotivoRechazo))
                .Select(c => c.MotivoRechazo!)
                .Distinct()
                .ToList();

            var esAplicable = condiciones.All(c => c.Cumplida) && calculo.EsValido;

            return new ResultadoEvaluacionPromocionVm
            {
                IdPromocion = promocion.Id_Promocion,
                NombrePromocion = promocion.Nombre,
                TipoDescuento = promocion.TipoDescuento,
                ValorDescuento = promocion.Valor,
                EsAplicable = esAplicable,
                Condiciones = condiciones,
                MotivosRechazo = motivos,
                ServiciosBeneficiados = beneficiados,
                ServiciosExcluidos = excluidos,
                SubtotalServiciosSolicitados = subtotal,
                BasePromocionable = calculo.BasePromocionable,
                ImporteDescuento = esAplicable ? calculo.ImporteDescuento : 0m,
                ImporteFinal = esAplicable ? calculo.ImporteFinal : subtotal,
                IdClientePromocionDisponible = esAplicable ? idClientePromoDisponible : null
            };
        }

        // ==================================================================
        // 3. CONSULTAS DE ELEGIBILIDAD EN SOLO LECTURA (SIN MODIFICAR BD)
        // ==================================================================
        public async Task<ResultadoEvaluacionPromocionVm?> EvaluarPromocionAsync(
            int idPromocion,
            DateOnly fechaPrestacion,
            IReadOnlyCollection<int> idsServiciosSolicitados,
            int? idCliente = null,
            bool requiereAsignacionCliente = false,
            IReadOnlyCollection<DayOfWeek>? diasPermitidos = null)
        {
            var promo = await _context.Promociones
                .AsNoTracking()
                .Include(p => p.PromoServicios)
                .FirstOrDefaultAsync(p => p.Id_Promocion == idPromocion);

            if (promo == null)
                return null;

            var idsServiciosUnicos = idsServiciosSolicitados.Where(id => id > 0).Distinct().ToList();
            var serviciosDb = await _context.Servicios
                .AsNoTracking()
                .Where(s => idsServiciosUnicos.Contains(s.Id_servicio) && s.Estado == EstadosRegistro.Activo)
                .Select(s => new ServicioSolicitadoDto
                {
                    IdServicio = s.Id_servicio,
                    Nombre = s.Nombre,
                    Precio = s.Precio
                })
                .ToListAsync();

            ClientePromocion? asignacion = null;
            if (requiereAsignacionCliente && idCliente is > 0)
            {
                asignacion = await _context.ClientePromociones
                    .AsNoTracking()
                    .Where(cp => cp.IdPromocion == idPromocion &&
                                 cp.IdCliente == idCliente.Value &&
                                 cp.IdTurno == null &&
                                 cp.Estado == EstadosClientePromocion.Disponible)
                    .OrderByDescending(cp => cp.FechaAsignacion)
                    .FirstOrDefaultAsync();
            }

            var requeridos = (promo.PromoServicios ?? Enumerable.Empty<PromoServicio>())
                .Select(ps => ps.IdServicio)
                .ToList();

            var contexto = new ContextoEvaluacionPromocionDto
            {
                FechaPrestacion = fechaPrestacion,
                ServiciosSolicitados = serviciosDb,
                IdCliente = idCliente,
                RequiereAsignacionCliente = requiereAsignacionCliente,
                DiasSemanaPermitidos = diasPermitidos
            };

            return ValidarCondicionesPromocion(promo, requeridos, contexto, asignacion);
        }

        public async Task<ResultadoPromocionesAplicablesVm> ObtenerPromocionesAplicablesAsync(
            DateOnly fechaPrestacion,
            IReadOnlyCollection<int> idsServiciosSolicitados,
            int? idCliente = null)
        {
            var idsUnicos = idsServiciosSolicitados.Where(id => id > 0).Distinct().ToList();
            var serviciosSolicitados = idsUnicos.Count == 0
                ? new List<ServicioSolicitadoDto>()
                : await _context.Servicios
                    .AsNoTracking()
                    .Where(s => idsUnicos.Contains(s.Id_servicio) && s.Estado == EstadosRegistro.Activo)
                    .OrderBy(s => s.Nombre)
                    .Select(s => new ServicioSolicitadoDto
                    {
                        IdServicio = s.Id_servicio,
                        Nombre = s.Nombre,
                        Precio = s.Precio
                    })
                    .ToListAsync();

            var subtotal = Math.Round(serviciosSolicitados.Sum(s => s.Precio), 2, MidpointRounding.AwayFromZero);
            var resultado = new ResultadoPromocionesAplicablesVm
            {
                FechaPrestacion = fechaPrestacion,
                SubtotalSinDescuento = subtotal,
                MaximoPromocionesPorTurno = 1
            };

            if (serviciosSolicitados.Count == 0)
                return resultado;

            var promociones = await _context.Promociones
                .AsNoTracking()
                .Include(p => p.PromoServicios)
                .Where(p => p.Estado == EstadosRegistro.Activo)
                .OrderBy(p => p.Nombre)
                .ToListAsync();

            Dictionary<int, ClientePromocion> asignacionesPorPromo = new();
            if (idCliente is > 0)
            {
                var asignaciones = await _context.ClientePromociones
                    .AsNoTracking()
                    .Where(cp => cp.IdCliente == idCliente.Value &&
                                 cp.IdTurno == null &&
                                 cp.Estado == EstadosClientePromocion.Disponible)
                    .ToListAsync();

                foreach (var cp in asignaciones)
                {
                    if (!asignacionesPorPromo.ContainsKey(cp.IdPromocion))
                        asignacionesPorPromo[cp.IdPromocion] = cp;
                }
            }

            var contexto = new ContextoEvaluacionPromocionDto
            {
                FechaPrestacion = fechaPrestacion,
                ServiciosSolicitados = serviciosSolicitados,
                IdCliente = idCliente,
                RequiereAsignacionCliente = false
            };

            foreach (var promo in promociones)
            {
                var requeridos = (promo.PromoServicios ?? Enumerable.Empty<PromoServicio>())
                    .Select(ps => ps.IdServicio)
                    .ToList();

                asignacionesPorPromo.TryGetValue(promo.Id_Promocion, out var cpDisponible);
                var eval = ValidarCondicionesPromocion(promo, requeridos, contexto, cpDisponible);

                if (eval.EsAplicable)
                {
                    if (cpDisponible != null)
                        eval.IdClientePromocionDisponible = cpDisponible.IdClientePromocion;

                    resultado.PromocionesAplicables.Add(eval);
                }
                else
                {
                    resultado.PromocionesNoAplicables.Add(eval);
                }
            }

            resultado.PromocionesAplicables = resultado.PromocionesAplicables
                .OrderByDescending(p => p.ImporteDescuento)
                .ThenBy(p => p.NombrePromocion)
                .ToList();

            return resultado;
        }

        public async Task<List<LandingPromocionVm>> ObtenerPromocionesPublicasVigentesAsync(DateOnly fechaReferencia)
        {
            var filas = await _context.Promociones
                .AsNoTracking()
                .Where(p => p.Estado == EstadosRegistro.Activo &&
                            p.FechaInicio <= fechaReferencia &&
                            p.FechaFin >= fechaReferencia &&
                            !p.ClientePromociones!.Any() &&
                            p.PromoServicios!.Any() &&
                            p.PromoServicios!.All(ps => ps.Servicio != null && ps.Servicio.Estado == EstadosRegistro.Activo))
                .OrderBy(p => p.FechaFin)
                .ThenBy(p => p.Nombre)
                .ThenBy(p => p.Id_Promocion)
                .Select(p => new
                {
                    p.Id_Promocion,
                    p.Nombre,
                    p.Descripcion,
                    p.TipoDescuento,
                    p.Valor,
                    p.FechaInicio,
                    p.FechaFin,
                    Servicios = p.PromoServicios!
                        .OrderBy(ps => ps.Servicio!.Nombre)
                        .Select(ps => ps.Servicio!.Nombre)
                        .ToList()
                })
                .ToListAsync();

            return filas.Select(p =>
            {
                var tipoNorm = TiposDescuentoPromocion.Normalizar(p.TipoDescuento);
                var esPorcentual = tipoNorm == TiposDescuentoPromocion.Porcentual;
                var etiqueta = esPorcentual
                    ? $"{p.Valor:0.##}% OFF"
                    : $"${p.Valor:N2} OFF";
                var serviciosUnicos = p.Servicios.Distinct().ToList();
                var requiereCombo = serviciosUnicos.Count > 1;
                var condicion = requiereCombo
                    ? $"Requiere seleccionar todos los servicios incluidos ({string.Join(" + ", serviciosUnicos)}) dentro de la vigencia."
                    : $"Aplica al reservar {serviciosUnicos.FirstOrDefault() ?? "el servicio incluido"} dentro de la vigencia.";

                return new LandingPromocionVm
                {
                    IdPromocion = p.Id_Promocion,
                    Nombre = p.Nombre,
                    Descripcion = string.IsNullOrWhiteSpace(p.Descripcion) ? null : p.Descripcion.Trim(),
                    TipoDescuento = p.TipoDescuento,
                    Valor = p.Valor,
                    EtiquetaDescuento = etiqueta,
                    FechaInicio = p.FechaInicio,
                    FechaFin = p.FechaFin,
                    ServiciosIncluidos = serviciosUnicos,
                    RequiereComboCompleto = requiereCombo,
                    CondicionAplicacion = condicion
                };
            }).ToList();
        }
    }
}

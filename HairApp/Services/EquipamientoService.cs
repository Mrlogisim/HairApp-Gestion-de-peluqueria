using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    /// <summary>
    /// Lógica de negocio para Equipamiento, clasificación múltiple DetalleEquipamiento,
    /// consulta de servicios asociados (ServicioEquipamiento) y protección ante Turnos.
    /// </summary>
    public class EquipamientoService
    {
        public const string MensajeBloqueoPorTurnos =
            "No es posible eliminar o desactivar este equipamiento porque está asociado a servicios que poseen turnos registrados.";

        public const string MensajeSerialCantidadUno =
            "Los equipamientos con número de serie deben registrarse de forma individual con cantidad igual a 1.";

        public const string MensajeSerialDuplicado =
            "Ya existe un equipamiento registrado con el número de serie ingresado.";

        private readonly ApplicationDbContext _context;
        private readonly AuditoriaService _auditoriaService;

        public EquipamientoService(ApplicationDbContext context, AuditoriaService auditoriaService)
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
            string.IsNullOrWhiteSpace(texto) ? null : NormalizarTexto(texto);

        private static int? NormalizarUsuarioAuditoria(int? idUsuario) =>
            idUsuario is > 0 ? idUsuario : null;

        public async Task<bool> TieneTurnosAsociadosAsync(int idEquipamiento)
        {
            return await _context.ServicioEquipamientos
                .AsNoTracking()
                .Where(se => se.IdEquipamiento == idEquipamiento)
                .AnyAsync(se => _context.TurnoDetalles.Any(td => td.Id_Servicio == se.IdServicio && td.Turno != null));
        }

        public async Task<EquipamientoResumenEliminacionVm?> ObtenerResumenEliminacionAsync(int idEquipamiento)
        {
            var data = await _context.Equipamientos
                .AsNoTracking()
                .Where(e => e.IdEquipamiento == idEquipamiento)
                .Select(e => new
                {
                    e.IdEquipamiento,
                    e.Nombre,
                    CantidadCategorias = e.DetalleEquipamientos!.Count(),
                    Servicios = e.ServicioEquipamientos!
                        .Select(se => new
                        {
                            se.Servicio!.Nombre,
                            TieneTurnos = _context.TurnoDetalles.Any(td => td.Id_Servicio == se.IdServicio && td.Turno != null)
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();

            if (data == null)
                return null;

            var tieneTurnos = data.Servicios.Any(s => s.TieneTurnos);
            var nombresServicios = data.Servicios.Select(s => s.Nombre).OrderBy(n => n).ToList();

            string advertencia;
            if (tieneTurnos)
            {
                advertencia = MensajeBloqueoPorTurnos;
            }
            else if (nombresServicios.Count > 0 || data.CantidadCategorias > 0)
            {
                var partes = new List<string>();
                if (data.CantidadCategorias > 0)
                    partes.Add($"{data.CantidadCategorias} clasificación(es)");
                if (nombresServicios.Count > 0)
                    partes.Add($"las asociaciones con {nombresServicios.Count} servicio(s): {string.Join(", ", nombresServicios)}");

                advertencia = $"Al eliminar este equipamiento se desvinculará de {string.Join(" y ", partes)}. Los servicios y categorías se conservarán intactos.";
            }
            else
            {
                advertencia = "Este equipamiento no posee servicios ni categorías asociadas.";
            }

            return new EquipamientoResumenEliminacionVm
            {
                IdEquipamiento = data.IdEquipamiento,
                Nombre = data.Nombre,
                CantidadCategorias = data.CantidadCategorias,
                CantidadServicios = nombresServicios.Count,
                NombresServicios = nombresServicios,
                TieneTurnosAsociados = tieneTurnos,
                PuedeEliminarODesactivar = !tieneTurnos,
                MensajeAdvertencia = advertencia
            };
        }

        public async Task<EquipamientoListadoVm> BuscarAsync(EquipamientoFiltroDto filtro)
        {
            var pagina = filtro.Pagina < 1 ? 1 : filtro.Pagina;
            var tamPagina = filtro.CantidadPorPagina < 1 ? 10 : filtro.CantidadPorPagina;
            var estado = string.IsNullOrWhiteSpace(filtro.Estado) ? EstadosEquipamiento.Activo : filtro.Estado.Trim();

            var query = _context.Equipamientos.AsNoTracking().AsQueryable();

            if (!string.Equals(estado, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                var estadoLower = estado.ToLower();
                query = query.Where(e => e.Estado.ToLower() == estadoLower);
            }

            if (!string.IsNullOrWhiteSpace(filtro.Search))
            {
                var term = NormalizarTexto(filtro.Search).ToLower();
                var esId = int.TryParse(filtro.Search.Trim(), out var idBuscado);
                query = query.Where(e =>
                    (esId && e.IdEquipamiento == idBuscado) ||
                    e.Nombre.ToLower().Contains(term) ||
                    (e.Marca != null && e.Marca.ToLower().Contains(term)) ||
                    (e.NroSerie != null && e.NroSerie.ToLower().Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(filtro.Marca))
            {
                var marca = NormalizarTexto(filtro.Marca).ToLower();
                query = query.Where(e => e.Marca != null && e.Marca.ToLower() == marca);
            }

            if (filtro.SoloSinCategoria)
            {
                query = query.Where(e => !e.DetalleEquipamientos!.Any());
            }
            else if (filtro.IdTipoEquipamiento.HasValue && filtro.IdTipoEquipamiento.Value > 0)
            {
                var idTipo = filtro.IdTipoEquipamiento.Value;
                query = query.Where(e => e.DetalleEquipamientos!.Any(d => d.IdTipoEquipamiento == idTipo));
            }

            var totalCount = await query.CountAsync();
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)tamPagina);
            if (pagina > totalPages) pagina = totalPages;

            var items = await query
                .OrderBy(e => e.Nombre)
                .ThenBy(e => e.NroSerie)
                .ThenBy(e => e.IdEquipamiento)
                .Skip((pagina - 1) * tamPagina)
                .Take(tamPagina)
                .Select(e => new EquipamientoItemVm
                {
                    IdEquipamiento = e.IdEquipamiento,
                    Nombre = e.Nombre,
                    Marca = e.Marca,
                    NroSerie = e.NroSerie,
                    Cantidad = e.Cantidad,
                    Estado = e.Estado,
                    Categorias = e.DetalleEquipamientos!
                        .OrderBy(d => d.TipoEquipamiento!.Nombre)
                        .Select(d => new CategoriaResumenVm
                        {
                            IdTipoEquipamiento = d.IdTipoEquipamiento,
                            Nombre = d.TipoEquipamiento!.Nombre,
                            EstadoTipoEquipo = d.TipoEquipamiento.EstadoTipoEquipo
                        })
                        .ToList(),
                    CantidadServiciosAsociados = e.ServicioEquipamientos!.Count(),
                    TieneTurnosAsociados = e.ServicioEquipamientos!
                        .Any(se => _context.TurnoDetalles.Any(td => td.Id_Servicio == se.IdServicio && td.Turno != null))
                })
                .ToListAsync();

            var totalActivos = await _context.Equipamientos
                .AsNoTracking()
                .CountAsync(e => e.Estado == EstadosEquipamiento.Activo);
            var totalMantenimiento = await _context.Equipamientos
                .AsNoTracking()
                .CountAsync(e => e.Estado == EstadosEquipamiento.EnMantenimiento);
            var totalInactivos = await _context.Equipamientos
                .AsNoTracking()
                .CountAsync(e => e.Estado == EstadosEquipamiento.Inactivo || e.Estado == EstadosEquipamiento.Eliminado);

            var marcas = await _context.Equipamientos
                .AsNoTracking()
                .Where(e => e.Marca != null && e.Marca != "")
                .Select(e => e.Marca!)
                .Distinct()
                .OrderBy(m => m)
                .ToListAsync();

            var categorias = await _context.TiposEquipamiento
                .AsNoTracking()
                .OrderBy(t => t.Nombre)
                .Select(t => new CategoriaResumenVm
                {
                    IdTipoEquipamiento = t.IdTipoEquipamiento,
                    Nombre = t.Nombre,
                    EstadoTipoEquipo = t.EstadoTipoEquipo
                })
                .ToListAsync();

            return new EquipamientoListadoVm
            {
                Items = items,
                Filtro = new EquipamientoFiltroDto
                {
                    Search = filtro.Search,
                    Marca = filtro.Marca,
                    IdTipoEquipamiento = filtro.IdTipoEquipamiento,
                    SoloSinCategoria = filtro.SoloSinCategoria,
                    Estado = estado,
                    Pagina = pagina,
                    CantidadPorPagina = tamPagina
                },
                TotalCount = totalCount,
                TotalPages = totalPages,
                TotalActivos = totalActivos,
                TotalEnMantenimiento = totalMantenimiento,
                TotalInactivos = totalInactivos,
                MarcasDisponibles = marcas,
                CategoriasDisponibles = categorias
            };
        }

        public async Task<List<EquipamientoResumenSimpleVm>> ObtenerActivosParaServiciosAsync(int? incluirDeServicioId = null)
        {
            var idsYaAsociados = new HashSet<int>();
            if (incluirDeServicioId.HasValue && incluirDeServicioId.Value > 0)
            {
                var vinculados = await _context.ServicioEquipamientos
                    .AsNoTracking()
                    .Where(se => se.IdServicio == incluirDeServicioId.Value)
                    .Select(se => se.IdEquipamiento)
                    .ToListAsync();
                idsYaAsociados = vinculados.ToHashSet();
            }

            return await _context.Equipamientos
                .AsNoTracking()
                .Where(e => e.Estado == EstadosEquipamiento.Activo || idsYaAsociados.Contains(e.IdEquipamiento))
                .OrderBy(e => e.Nombre)
                .ThenBy(e => e.NroSerie)
                .Select(e => new EquipamientoResumenSimpleVm
                {
                    IdEquipamiento = e.IdEquipamiento,
                    Nombre = e.Nombre,
                    Marca = e.Marca,
                    NroSerie = e.NroSerie,
                    Cantidad = e.Cantidad,
                    Estado = e.Estado
                })
                .ToListAsync();
        }

        public async Task<EquipamientoDetalleVm?> ObtenerDetalleAsync(int id)
        {
            return await _context.Equipamientos
                .AsNoTracking()
                .Where(e => e.IdEquipamiento == id)
                .Select(e => new EquipamientoDetalleVm
                {
                    IdEquipamiento = e.IdEquipamiento,
                    Nombre = e.Nombre,
                    Marca = e.Marca,
                    NroSerie = e.NroSerie,
                    Cantidad = e.Cantidad,
                    Estado = e.Estado,
                    Categorias = e.DetalleEquipamientos!
                        .OrderBy(d => d.TipoEquipamiento!.Nombre)
                        .Select(d => new CategoriaResumenVm
                        {
                            IdTipoEquipamiento = d.IdTipoEquipamiento,
                            Nombre = d.TipoEquipamiento!.Nombre,
                            EstadoTipoEquipo = d.TipoEquipamiento.EstadoTipoEquipo
                        })
                        .ToList(),
                    Servicios = e.ServicioEquipamientos!
                        .OrderBy(se => se.Servicio!.Nombre)
                        .Select(se => new ServicioAsociadoEquipamientoVm
                        {
                            IdServicio = se.IdServicio,
                            Nombre = se.Servicio!.Nombre,
                            Estado = se.Servicio.Estado,
                            CantidadRequerida = se.CantidadRequerida,
                            TieneTurnos = _context.TurnoDetalles.Any(td => td.Id_Servicio == se.IdServicio && td.Turno != null)
                        })
                        .ToList(),
                    TieneTurnosAsociados = e.ServicioEquipamientos!
                        .Any(se => _context.TurnoDetalles.Any(td => td.Id_Servicio == se.IdServicio && td.Turno != null))
                })
                .FirstOrDefaultAsync();
        }

        private async Task<(ServiceResult? Error, string Nombre, string? Marca, string? NroSerie, string Estado, List<int> TiposUnicos)>
            ValidarDatosComunesAsync(
                string? nombreRaw,
                string? marcaRaw,
                string? nroSerieRaw,
                int cantidad,
                string? estadoRaw,
                IEnumerable<int>? tiposIdsRaw,
                bool esAlta,
                int idExcluir = 0)
        {
            var nombre = NormalizarTexto(nombreRaw);
            var marca = TrimOrNull(marcaRaw);
            var nroSerie = TrimOrNull(nroSerieRaw);

            if (string.IsNullOrEmpty(nombre))
                return (ServiceResult.Fail("El nombre del equipamiento es obligatorio.", "Nombre"), nombre, marca, nroSerie, string.Empty, new());

            if (nombre.Length > 150)
                return (ServiceResult.Fail("El nombre del equipamiento no puede superar los 150 caracteres.", "Nombre"), nombre, marca, nroSerie, string.Empty, new());

            if (marca != null && marca.Length > 100)
                return (ServiceResult.Fail("La marca no puede superar los 100 caracteres.", "Marca"), nombre, marca, nroSerie, string.Empty, new());

            if (nroSerie != null && nroSerie.Length > 100)
                return (ServiceResult.Fail("El número de serie no puede superar los 100 caracteres.", "NroSerie"), nombre, marca, nroSerie, string.Empty, new());

            if (cantidad <= 0)
                return (ServiceResult.Fail("La cantidad debe ser un número entero positivo mayor a 0.", "Cantidad"), nombre, marca, nroSerie, string.Empty, new());

            if (nroSerie != null && cantidad != 1)
                return (ServiceResult.Fail(MensajeSerialCantidadUno, "Cantidad"), nombre, marca, nroSerie, string.Empty, new());

            if (nroSerie != null)
            {
                var serialLower = nroSerie.ToLowerInvariant();
                var serialDuplicado = await _context.Equipamientos
                    .AsNoTracking()
                    .AnyAsync(e => e.NroSerie != null && e.NroSerie.ToLower() == serialLower && e.IdEquipamiento != idExcluir);

                if (serialDuplicado)
                    return (ServiceResult.Fail(MensajeSerialDuplicado, "NroSerie"), nombre, marca, nroSerie, string.Empty, new());
            }

            var estado = string.IsNullOrWhiteSpace(estadoRaw)
                ? EstadosEquipamiento.Activo
                : EstadosEquipamiento.Normalizar(estadoRaw);

            if (estado == null || (esAlta && estado == EstadosEquipamiento.Eliminado))
            {
                return (ServiceResult.Fail("El estado del equipamiento no es válido.", "Estado"), nombre, marca, nroSerie, string.Empty, new());
            }

            var tiposBrutos = (tiposIdsRaw ?? Enumerable.Empty<int>()).ToList();
            if (tiposBrutos.Any(id => id <= 0))
                return (ServiceResult.Fail("Se incluyó una categoría inválida.", "TiposEquipamientoIds"), nombre, marca, nroSerie, estado, new());

            var tiposUnicos = tiposBrutos.Distinct().ToList();
            if (tiposUnicos.Count > 0)
            {
                var tiposExistentes = await _context.TiposEquipamiento
                    .AsNoTracking()
                    .Where(t => tiposUnicos.Contains(t.IdTipoEquipamiento))
                    .Select(t => t.IdTipoEquipamiento)
                    .ToListAsync();

                if (tiposExistentes.Count != tiposUnicos.Count)
                    return (ServiceResult.Fail("Una o más categorías seleccionadas no existen.", "TiposEquipamientoIds"), nombre, marca, nroSerie, estado, new());
            }

            return (null, nombre, marca, nroSerie, estado, tiposUnicos);
        }

        public async Task<ServiceResult<Equipamiento>> CrearAsync(EquipamientoCrearDto dto, int? idUsuario)
        {
            var validacion = await ValidarDatosComunesAsync(
                dto.Nombre,
                dto.Marca,
                dto.NroSerie,
                dto.Cantidad,
                dto.Estado,
                dto.TiposEquipamientoIds,
                esAlta: true);

            if (validacion.Error != null)
                return ServiceResult<Equipamiento>.Fail(validacion.Error.Message);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var equipamiento = new Equipamiento
                {
                    Nombre = validacion.Nombre,
                    Marca = validacion.Marca,
                    NroSerie = validacion.NroSerie,
                    Cantidad = dto.Cantidad,
                    Estado = validacion.Estado
                };

                _context.Equipamientos.Add(equipamiento);
                await _context.SaveChangesAsync();

                foreach (var idTipo in validacion.TiposUnicos)
                {
                    _context.DetallesEquipamiento.Add(new DetalleEquipamiento
                    {
                        IdTipoEquipamiento = idTipo,
                        IdEquipamiento = equipamiento.IdEquipamiento
                    });
                }

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Alta",
                    "Equipamiento",
                    ResultadosAuditoria.Exito,
                    $"Alta de equipamiento #{equipamiento.IdEquipamiento}: '{equipamiento.Nombre}' (Cant: {equipamiento.Cantidad}, Serie: {equipamiento.NroSerie ?? "N/A"}, Categorías: {validacion.TiposUnicos.Count}, Estado: {equipamiento.Estado}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Equipamiento>.Ok(equipamiento, "Equipamiento registrado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Equipamiento>.Fail("No se pudo registrar el equipamiento. Verifique los datos e intente nuevamente.");
            }
        }

        public async Task<ServiceResult<Equipamiento>> ModificarAsync(EquipamientoEditarDto dto, int? idUsuario)
        {
            if (dto.IdEquipamiento <= 0)
                return ServiceResult<Equipamiento>.Fail("Identificador de equipamiento inválido.");

            var existente = await _context.Equipamientos
                .FirstOrDefaultAsync(e => e.IdEquipamiento == dto.IdEquipamiento);
            if (existente == null)
                return ServiceResult<Equipamiento>.Fail("El equipamiento indicado no existe.");

            // Validar primero bloqueo por turnos ante intento de desactivación o estado eliminado/suspendido
            if (EstadosEquipamiento.EsEstadoDesactivacion(dto.Estado) && await TieneTurnosAsociadosAsync(dto.IdEquipamiento))
                return ServiceResult<Equipamiento>.Fail(MensajeBloqueoPorTurnos);

            var validacion = await ValidarDatosComunesAsync(
                dto.Nombre,
                dto.Marca,
                dto.NroSerie,
                dto.Cantidad,
                dto.Estado,
                dto.TiposEquipamientoIds,
                esAlta: false,
                idExcluir: dto.IdEquipamiento);

            if (validacion.Error != null)
                return ServiceResult<Equipamiento>.Fail(validacion.Error.Message);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                if (EstadosEquipamiento.EsEstadoDesactivacion(validacion.Estado) &&
                    await TieneTurnosAsociadosAsync(dto.IdEquipamiento))
                {
                    await tx.RollbackAsync();
                    return ServiceResult<Equipamiento>.Fail(MensajeBloqueoPorTurnos);
                }

                var estadoAnterior = existente.Estado;
                existente.Nombre = validacion.Nombre;
                existente.Marca = validacion.Marca;
                existente.NroSerie = validacion.NroSerie;
                existente.Cantidad = dto.Cantidad;
                existente.Estado = validacion.Estado;

                // Sincronizar clasificaciones sin afectar ServicioEquipamiento
                var detallesActuales = await _context.DetallesEquipamiento
                    .Where(d => d.IdEquipamiento == existente.IdEquipamiento)
                    .ToListAsync();

                var idsActuales = detallesActuales.Select(d => d.IdTipoEquipamiento).ToHashSet();
                var idsNuevos = validacion.TiposUnicos.ToHashSet();

                var paraEliminar = detallesActuales
                    .Where(d => !idsNuevos.Contains(d.IdTipoEquipamiento))
                    .ToList();
                if (paraEliminar.Count > 0)
                {
                    _context.DetallesEquipamiento.RemoveRange(paraEliminar);
                }

                var paraAgregar = validacion.TiposUnicos
                    .Where(idTipo => !idsActuales.Contains(idTipo))
                    .ToList();
                foreach (var idTipo in paraAgregar)
                {
                    _context.DetallesEquipamiento.Add(new DetalleEquipamiento
                    {
                        IdTipoEquipamiento = idTipo,
                        IdEquipamiento = existente.IdEquipamiento
                    });
                }

                var cambioEstado = !string.Equals(estadoAnterior, existente.Estado, StringComparison.Ordinal);
                var cambioClasificacion = paraEliminar.Count > 0 || paraAgregar.Count > 0;
                var resumenCambios = $"Modificación de equipamiento #{existente.IdEquipamiento}: '{existente.Nombre}' (Cant: {existente.Cantidad}, Estado: {estadoAnterior} -> {existente.Estado}";
                if (cambioClasificacion)
                    resumenCambios += $", Clasificación actualizada +{paraAgregar.Count}/-{paraEliminar.Count}";
                resumenCambios += ").";

                var tipoAccion = cambioEstado && EstadosEquipamiento.EsEstadoDesactivacion(existente.Estado)
                    ? "Baja"
                    : "Modificacion";

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    tipoAccion,
                    "Equipamiento",
                    ResultadosAuditoria.Exito,
                    resumenCambios);

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Equipamiento>.Ok(existente, "Equipamiento actualizado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Equipamiento>.Fail("No se pudo actualizar el equipamiento. Verifique los datos e intente nuevamente.");
            }
        }

        public async Task<ServiceResult> DesactivarAsync(int id, int? idUsuario)
        {
            if (id <= 0)
                return ServiceResult.Fail("Identificador de equipamiento inválido.");

            var existente = await _context.Equipamientos.FirstOrDefaultAsync(e => e.IdEquipamiento == id);
            if (existente == null)
                return ServiceResult.Fail("El equipamiento indicado no existe.");

            if (await TieneTurnosAsociadosAsync(id))
                return ServiceResult.Fail(MensajeBloqueoPorTurnos);

            if (existente.Estado == EstadosEquipamiento.Inactivo)
                return ServiceResult.Ok("El equipamiento ya se encuentra inactivo.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                if (await TieneTurnosAsociadosAsync(id))
                {
                    await tx.RollbackAsync();
                    return ServiceResult.Fail(MensajeBloqueoPorTurnos);
                }

                existente.Estado = EstadosEquipamiento.Inactivo;

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Baja",
                    "Equipamiento",
                    ResultadosAuditoria.Exito,
                    $"Desactivación de equipamiento #{existente.IdEquipamiento}: '{existente.Nombre}'.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult.Ok("Equipamiento desactivado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo desactivar el equipamiento. Intente nuevamente.");
            }
        }

        public async Task<ServiceResult> ReactivarAsync(int id, int? idUsuario)
        {
            if (id <= 0)
                return ServiceResult.Fail("Identificador de equipamiento inválido.");

            var existente = await _context.Equipamientos.FirstOrDefaultAsync(e => e.IdEquipamiento == id);
            if (existente == null)
                return ServiceResult.Fail("El equipamiento indicado no existe.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                existente.Estado = EstadosEquipamiento.Activo;

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Reactivacion",
                    "Equipamiento",
                    ResultadosAuditoria.Exito,
                    $"Reactivación de equipamiento #{existente.IdEquipamiento}: '{existente.Nombre}'.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult.Ok("Equipamiento reactivado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo reactivar el equipamiento. Intente nuevamente.");
            }
        }

        /// <summary>
        /// Elimina el equipamiento si ningún servicio asociado registra turnos en TurnoDetalles.
        /// Desvincula explícitamente DetalleEquipamiento y ServicioEquipamiento preservando Servicios y TipoEquipamiento.
        /// </summary>
        public async Task<ServiceResult> EliminarAsync(int id, int? idUsuario)
        {
            if (id <= 0)
                return ServiceResult.Fail("Identificador de equipamiento inválido.");

            var existente = await _context.Equipamientos.FirstOrDefaultAsync(e => e.IdEquipamiento == id);
            if (existente == null)
                return ServiceResult.Fail("El equipamiento indicado no existe.");

            if (await TieneTurnosAsociadosAsync(id))
                return ServiceResult.Fail(MensajeBloqueoPorTurnos);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                if (await TieneTurnosAsociadosAsync(id))
                {
                    await tx.RollbackAsync();
                    return ServiceResult.Fail(MensajeBloqueoPorTurnos);
                }

                var detalles = await _context.DetallesEquipamiento
                    .Where(d => d.IdEquipamiento == id)
                    .ToListAsync();
                if (detalles.Count > 0)
                    _context.DetallesEquipamiento.RemoveRange(detalles);

                var serviciosAsociados = await _context.ServicioEquipamientos
                    .Where(se => se.IdEquipamiento == id)
                    .ToListAsync();
                if (serviciosAsociados.Count > 0)
                    _context.ServicioEquipamientos.RemoveRange(serviciosAsociados);

                var nombre = existente.Nombre;
                _context.Equipamientos.Remove(existente);

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Eliminacion",
                    "Equipamiento",
                    ResultadosAuditoria.Exito,
                    $"Eliminación de equipamiento #{id} ('{nombre}'). Clasificaciones desvinculadas: {detalles.Count}, servicios desvinculados (sin turnos): {serviciosAsociados.Count}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult.Ok($"Equipamiento '{nombre}' eliminado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo eliminar el equipamiento. Intente nuevamente.");
            }
        }
    }
}

using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    /// <summary>
    /// Lógica de negocio para la gestión de categorías de equipamiento (TipoEquipamiento)
    /// y desvincular asociaciones DetalleEquipamiento sin eliminar Equipamientos ni Servicios.
    /// </summary>
    public class TipoEquipamientoService
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditoriaService _auditoriaService;

        public TipoEquipamientoService(ApplicationDbContext context, AuditoriaService auditoriaService)
        {
            _context = context;
            _auditoriaService = auditoriaService;
        }

        private static string NormalizarNombre(string? nombre)
        {
            if (string.IsNullOrWhiteSpace(nombre))
                return string.Empty;

            return Regex.Replace(nombre.Trim(), @"\s+", " ");
        }

        private static string? TrimOrNull(string? valor) =>
            string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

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

        private static int? NormalizarUsuarioAuditoria(int? idUsuario) =>
            idUsuario is > 0 ? idUsuario : null;

        public async Task<TipoEquipamientoListadoVm> BuscarAsync(TipoEquipamientoFiltroDto filtro)
        {
            var pagina = filtro.Pagina < 1 ? 1 : filtro.Pagina;
            var tamPagina = filtro.CantidadPorPagina < 1 ? 10 : filtro.CantidadPorPagina;
            var estado = string.IsNullOrWhiteSpace(filtro.Estado) ? EstadosRegistro.Activo : filtro.Estado.Trim();

            var query = _context.TiposEquipamiento.AsNoTracking().AsQueryable();

            if (!string.Equals(estado, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                var estadoLower = estado.ToLower();
                query = query.Where(t => t.EstadoTipoEquipo.ToLower() == estadoLower);
            }

            if (!string.IsNullOrWhiteSpace(filtro.Search))
            {
                var term = NormalizarNombre(filtro.Search).ToLower();
                var esId = int.TryParse(filtro.Search.Trim(), out var idBuscado);
                query = query.Where(t =>
                    (esId && t.IdTipoEquipamiento == idBuscado) ||
                    t.Nombre.ToLower().Contains(term) ||
                    (t.Descripcion != null && t.Descripcion.ToLower().Contains(term)));
            }

            var totalCount = await query.CountAsync();
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)tamPagina);
            if (pagina > totalPages) pagina = totalPages;

            var items = await query
                .OrderBy(t => t.Nombre)
                .ThenBy(t => t.IdTipoEquipamiento)
                .Skip((pagina - 1) * tamPagina)
                .Take(tamPagina)
                .Select(t => new TipoEquipamientoItemVm
                {
                    IdTipoEquipamiento = t.IdTipoEquipamiento,
                    Nombre = t.Nombre,
                    Descripcion = t.Descripcion,
                    EstadoTipoEquipo = t.EstadoTipoEquipo,
                    CantidadEquipamientos = t.DetalleEquipamientos!.Count()
                })
                .ToListAsync();

            var totalActivos = await _context.TiposEquipamiento
                .AsNoTracking()
                .CountAsync(t => t.EstadoTipoEquipo == EstadosRegistro.Activo);
            var totalInactivos = await _context.TiposEquipamiento
                .AsNoTracking()
                .CountAsync(t => t.EstadoTipoEquipo == EstadosRegistro.Inactivo);

            return new TipoEquipamientoListadoVm
            {
                Items = items,
                Filtro = new TipoEquipamientoFiltroDto
                {
                    Search = filtro.Search,
                    Estado = estado,
                    Pagina = pagina,
                    CantidadPorPagina = tamPagina
                },
                TotalCount = totalCount,
                TotalPages = totalPages,
                TotalActivos = totalActivos,
                TotalInactivos = totalInactivos
            };
        }

        public async Task<List<CategoriaResumenVm>> ObtenerActivosAsync()
        {
            return await _context.TiposEquipamiento
                .AsNoTracking()
                .Where(t => t.EstadoTipoEquipo == EstadosRegistro.Activo)
                .OrderBy(t => t.Nombre)
                .Select(t => new CategoriaResumenVm
                {
                    IdTipoEquipamiento = t.IdTipoEquipamiento,
                    Nombre = t.Nombre,
                    EstadoTipoEquipo = t.EstadoTipoEquipo
                })
                .ToListAsync();
        }

        public async Task<List<CategoriaResumenVm>> ObtenerTodosParaFiltroAsync()
        {
            return await _context.TiposEquipamiento
                .AsNoTracking()
                .OrderBy(t => t.Nombre)
                .Select(t => new CategoriaResumenVm
                {
                    IdTipoEquipamiento = t.IdTipoEquipamiento,
                    Nombre = t.Nombre,
                    EstadoTipoEquipo = t.EstadoTipoEquipo
                })
                .ToListAsync();
        }

        public async Task<TipoEquipamientoDetalleVm?> ObtenerDetalleAsync(int id)
        {
            return await _context.TiposEquipamiento
                .AsNoTracking()
                .Where(t => t.IdTipoEquipamiento == id)
                .Select(t => new TipoEquipamientoDetalleVm
                {
                    IdTipoEquipamiento = t.IdTipoEquipamiento,
                    Nombre = t.Nombre,
                    Descripcion = t.Descripcion,
                    EstadoTipoEquipo = t.EstadoTipoEquipo,
                    Equipamientos = t.DetalleEquipamientos!
                        .OrderBy(d => d.Equipamiento!.Nombre)
                        .Select(d => new EquipamientoResumenSimpleVm
                        {
                            IdEquipamiento = d.Equipamiento!.IdEquipamiento,
                            Nombre = d.Equipamiento.Nombre,
                            Marca = d.Equipamiento.Marca,
                            NroSerie = d.Equipamiento.NroSerie,
                            Cantidad = d.Equipamiento.Cantidad,
                            Estado = d.Equipamiento.Estado
                        })
                        .ToList()
                })
                .FirstOrDefaultAsync();
        }

        public async Task<bool> ExisteDuplicadoAsync(string nombre, int idExcluir = 0)
        {
            var nombreNorm = NormalizarNombre(nombre).ToLowerInvariant();
            if (string.IsNullOrEmpty(nombreNorm)) return false;

            var existentes = await _context.TiposEquipamiento
                .AsNoTracking()
                .Where(t => t.IdTipoEquipamiento != idExcluir)
                .Select(t => t.Nombre)
                .ToListAsync();

            return existentes.Any(n => NormalizarNombre(n).ToLowerInvariant() == nombreNorm);
        }

        public async Task<ServiceResult<TipoEquipamiento>> CrearAsync(TipoEquipamientoCrearDto dto, int? idUsuario)
        {
            var nombre = NormalizarNombre(dto.Nombre);
            var descripcion = TrimOrNull(dto.Descripcion);
            var estado = NormalizarEstado(dto.EstadoTipoEquipo);

            if (string.IsNullOrEmpty(nombre))
                return ServiceResult<TipoEquipamiento>.Fail("El nombre de la categoría es obligatorio.", nameof(dto.Nombre));

            if (nombre.Length > 120)
                return ServiceResult<TipoEquipamiento>.Fail("El nombre no puede superar los 120 caracteres.", nameof(dto.Nombre));

            if (descripcion != null && descripcion.Length > 500)
                return ServiceResult<TipoEquipamiento>.Fail("La descripción no puede superar los 500 caracteres.", nameof(dto.Descripcion));

            if (estado == null)
                return ServiceResult<TipoEquipamiento>.Fail("El estado indicado no es válido (valores permitidos: Activo o Inactivo).", nameof(dto.EstadoTipoEquipo));

            if (await ExisteDuplicadoAsync(nombre))
                return ServiceResult<TipoEquipamiento>.Fail($"Ya existe una categoría de equipamiento con el nombre '{nombre}'.", nameof(dto.Nombre));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var entidad = new TipoEquipamiento
                {
                    Nombre = nombre,
                    Descripcion = descripcion,
                    EstadoTipoEquipo = estado
                };

                _context.TiposEquipamiento.Add(entidad);
                await _context.SaveChangesAsync();

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Alta",
                    "TipoEquipamiento",
                    ResultadosAuditoria.Exito,
                    $"Alta de tipo de equipamiento #{entidad.IdTipoEquipamiento}: '{entidad.Nombre}' ({entidad.EstadoTipoEquipo}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<TipoEquipamiento>.Ok(entidad, "Tipo de equipamiento registrado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<TipoEquipamiento>.Fail("No se pudo registrar el tipo de equipamiento. Intente nuevamente.");
            }
        }

        public async Task<ServiceResult<TipoEquipamiento>> ModificarAsync(TipoEquipamientoEditarDto dto, int? idUsuario)
        {
            if (dto.IdTipoEquipamiento <= 0)
                return ServiceResult<TipoEquipamiento>.Fail("Identificador de categoría inválido.");

            var existente = await _context.TiposEquipamiento
                .FirstOrDefaultAsync(t => t.IdTipoEquipamiento == dto.IdTipoEquipamiento);
            if (existente == null)
                return ServiceResult<TipoEquipamiento>.Fail("El tipo de equipamiento indicado no existe.");

            var nombre = NormalizarNombre(dto.Nombre);
            var descripcion = TrimOrNull(dto.Descripcion);
            var estado = NormalizarEstado(dto.EstadoTipoEquipo);

            if (string.IsNullOrEmpty(nombre))
                return ServiceResult<TipoEquipamiento>.Fail("El nombre de la categoría es obligatorio.", nameof(dto.Nombre));

            if (nombre.Length > 120)
                return ServiceResult<TipoEquipamiento>.Fail("El nombre no puede superar los 120 caracteres.", nameof(dto.Nombre));

            if (descripcion != null && descripcion.Length > 500)
                return ServiceResult<TipoEquipamiento>.Fail("La descripción no puede superar los 500 caracteres.", nameof(dto.Descripcion));

            if (estado == null)
                return ServiceResult<TipoEquipamiento>.Fail("El estado indicado no es válido (valores permitidos: Activo o Inactivo).", nameof(dto.EstadoTipoEquipo));

            if (await ExisteDuplicadoAsync(nombre, dto.IdTipoEquipamiento))
                return ServiceResult<TipoEquipamiento>.Fail($"Ya existe otra categoría de equipamiento con el nombre '{nombre}'.", nameof(dto.Nombre));

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                existente.Nombre = nombre;
                existente.Descripcion = descripcion;
                existente.EstadoTipoEquipo = estado;

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Modificacion",
                    "TipoEquipamiento",
                    ResultadosAuditoria.Exito,
                    $"Modificación de tipo de equipamiento #{existente.IdTipoEquipamiento}: '{existente.Nombre}' ({existente.EstadoTipoEquipo}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<TipoEquipamiento>.Ok(existente, "Tipo de equipamiento actualizado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<TipoEquipamiento>.Fail("No se pudo actualizar el tipo de equipamiento. Intente nuevamente.");
            }
        }

        /// <summary>
        /// Elimina el TipoEquipamiento desvinculando únicamente sus filas en DetalleEquipamiento,
        /// conservando intactos los registros de Equipamiento, ServicioEquipamiento y Turnos.
        /// </summary>
        public async Task<ServiceResult> EliminarAsync(int id, int? idUsuario)
        {
            if (id <= 0)
                return ServiceResult.Fail("Identificador de categoría inválido.");

            var existente = await _context.TiposEquipamiento
                .FirstOrDefaultAsync(t => t.IdTipoEquipamiento == id);
            if (existente == null)
                return ServiceResult.Fail("El tipo de equipamiento indicado no existe.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var asociaciones = await _context.DetallesEquipamiento
                    .Where(d => d.IdTipoEquipamiento == id)
                    .ToListAsync();

                if (asociaciones.Count > 0)
                {
                    _context.DetallesEquipamiento.RemoveRange(asociaciones);
                }

                var nombre = existente.Nombre;
                _context.TiposEquipamiento.Remove(existente);

                _auditoriaService.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Baja",
                    "TipoEquipamiento",
                    ResultadosAuditoria.Exito,
                    $"Eliminación de tipo de equipamiento #{id} ('{nombre}'). Equipamientos desvinculados y conservados: {asociaciones.Count}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var mensaje = asociaciones.Count > 0
                    ? $"Categoría '{nombre}' eliminada correctamente. Se desvinculó de {asociaciones.Count} equipamiento(s), los cuales fueron conservados."
                    : $"Categoría '{nombre}' eliminada correctamente.";

                return ServiceResult.Ok(mensaje);
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo eliminar el tipo de equipamiento. Intente nuevamente.");
            }
        }
    }
}

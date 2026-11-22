using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    /// <summary>
    /// Gestión del catálogo de insumos (nivel 1 del inventario: TipoInsumo).
    /// </summary>
    public class TipoInsumoService
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditoriaService _auditoriaService;

        public TipoInsumoService(ApplicationDbContext context, AuditoriaService auditoriaService)
        {
            _context = context;
            _auditoriaService = auditoriaService;
        }

        // Métodos compatibles con consumidores existentes (ej. ServiciosController)
        public async Task<List<TipoInsumo>> ObtenerTodosAsync(string? search = null)
        {
            var query = _context.TiposInsumo
                .AsNoTracking()
                .Where(t => t.EstadoTipoInsumo == EstadosRegistro.Activo);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(t =>
                    t.Nombre.ToLower().Contains(term) ||
                    (t.Marca != null && t.Marca.ToLower().Contains(term)) ||
                    t.UnidadMedida.ToLower().Contains(term));
            }

            return await query.OrderBy(t => t.Nombre).ToListAsync();
        }

        public async Task<List<TipoInsumo>> ObtenerActivosAsync()
        {
            return await _context.TiposInsumo
                .AsNoTracking()
                .Where(t => t.EstadoTipoInsumo == EstadosRegistro.Activo)
                .OrderBy(t => t.Nombre)
                .ToListAsync();
        }

        public async Task<TipoInsumo?> ObtenerPorIdAsync(int id)
        {
            return await _context.TiposInsumo.FirstOrDefaultAsync(t => t.IdTipoInsumo == id);
        }

        public async Task CrearAsync(TipoInsumo tipoInsumo)
        {
            if (string.IsNullOrWhiteSpace(tipoInsumo.EstadoTipoInsumo))
                tipoInsumo.EstadoTipoInsumo = EstadosRegistro.Activo;

            _context.Add(tipoInsumo);
            await _context.SaveChangesAsync();
        }

        public async Task ActualizarAsync(TipoInsumo tipoInsumo)
        {
            var existente = await _context.TiposInsumo.FindAsync(tipoInsumo.IdTipoInsumo);
            if (existente == null) return;

            existente.Nombre = tipoInsumo.Nombre;
            existente.Marca = tipoInsumo.Marca;
            existente.UnidadMedida = tipoInsumo.UnidadMedida;
            existente.ContenidoNeto = tipoInsumo.ContenidoNeto;
            existente.StockMinimo = tipoInsumo.StockMinimo;

            await _context.SaveChangesAsync();
        }

        public async Task EliminarAsync(int id)
        {
            var tipo = await _context.TiposInsumo.FindAsync(id);
            if (tipo != null)
            {
                tipo.EstadoTipoInsumo = EstadosRegistro.Inactivo;
                await _context.SaveChangesAsync();
            }
        }

        public async Task<bool> ExisteAsync(int id)
        {
            return await _context.TiposInsumo.AnyAsync(t => t.IdTipoInsumo == id);
        }

        // ------------------------------------------------------------------
        // Operaciones completas del SRS (Buscar, Consultar, Alta, Modificar, Baja)
        // ------------------------------------------------------------------
        public async Task<TipoInsumoListadoVm> BuscarAsync(TipoInsumoFiltroDto filtro)
        {
            var pagina = filtro.Pagina < 1 ? 1 : filtro.Pagina;
            var tamPagina = filtro.CantidadPorPagina < 1 ? 10 : filtro.CantidadPorPagina;
            var estado = string.IsNullOrWhiteSpace(filtro.Estado) ? EstadosRegistro.Activo : filtro.Estado.Trim();

            var query = _context.TiposInsumo.AsNoTracking().AsQueryable();

            if (!string.Equals(estado, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(t => t.EstadoTipoInsumo == estado);
            }

            if (!string.IsNullOrWhiteSpace(filtro.Search))
            {
                var term = filtro.Search.Trim().ToLower();
                var esId = int.TryParse(filtro.Search.Trim(), out var idBuscado);
                query = query.Where(t =>
                    (esId && t.IdTipoInsumo == idBuscado) ||
                    t.Nombre.ToLower().Contains(term) ||
                    (t.Marca != null && t.Marca.ToLower().Contains(term)) ||
                    t.UnidadMedida.ToLower().Contains(term));
            }

            if (!string.IsNullOrWhiteSpace(filtro.Marca))
            {
                var marca = filtro.Marca.Trim().ToLower();
                query = query.Where(t => t.Marca != null && t.Marca.ToLower() == marca);
            }

            if (!string.IsNullOrWhiteSpace(filtro.UnidadMedida))
            {
                var um = filtro.UnidadMedida.Trim().ToLower();
                query = query.Where(t => t.UnidadMedida.ToLower() == um);
            }

            var totalCount = await query.CountAsync();
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)tamPagina);
            if (pagina > totalPages) pagina = totalPages;

            var items = await query
                .OrderBy(t => t.Nombre)
                .ThenBy(t => t.Marca)
                .Skip((pagina - 1) * tamPagina)
                .Take(tamPagina)
                .ToListAsync();

            var totalActivos = await _context.TiposInsumo.CountAsync(t => t.EstadoTipoInsumo == EstadosRegistro.Activo);
            var totalInactivos = await _context.TiposInsumo.CountAsync(t => t.EstadoTipoInsumo == EstadosRegistro.Inactivo);

            var marcas = await _context.TiposInsumo
                .AsNoTracking()
                .Where(t => t.Marca != null && t.Marca != "")
                .Select(t => t.Marca!)
                .Distinct()
                .OrderBy(m => m)
                .ToListAsync();

            var unidades = await _context.TiposInsumo
                .AsNoTracking()
                .Select(t => t.UnidadMedida)
                .Distinct()
                .OrderBy(u => u)
                .ToListAsync();

            filtro.Pagina = pagina;
            filtro.CantidadPorPagina = tamPagina;
            filtro.Estado = estado;

            return new TipoInsumoListadoVm
            {
                Items = items,
                Filtro = filtro,
                TotalCount = totalCount,
                TotalPages = totalPages,
                TotalActivos = totalActivos,
                TotalInactivos = totalInactivos,
                MarcasDisponibles = marcas,
                UnidadesDisponibles = unidades
            };
        }

        public async Task<bool> ExisteDuplicadoAsync(string nombre, string? marca, decimal contenidoNeto, int idExcluir = 0)
        {
            var nombreNorm = (nombre ?? string.Empty).Trim().ToLower();
            var marcaNorm = (marca ?? string.Empty).Trim().ToLower();

            return await _context.TiposInsumo.AnyAsync(t =>
                t.IdTipoInsumo != idExcluir &&
                t.Nombre.Trim().ToLower() == nombreNorm &&
                (t.Marca ?? string.Empty).Trim().ToLower() == marcaNorm &&
                t.ContenidoNeto == contenidoNeto);
        }

        public async Task<TipoInsumoDetalleVm?> ObtenerDetalleAsync(int id)
        {
            var tipo = await _context.TiposInsumo
                .AsNoTracking()
                .Include(t => t.Lotes!)
                .ThenInclude(l => l.Compra)
                .Include(t => t.Lotes!)
                .ThenInclude(l => l.Insumos)
                .FirstOrDefaultAsync(t => t.IdTipoInsumo == id);

            if (tipo == null) return null;

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var todosInsumos = (tipo.Lotes ?? Enumerable.Empty<LoteInsumo>())
                .SelectMany(l => l.Insumos ?? Enumerable.Empty<Insumo>())
                .ToList();

            var cerrados = todosInsumos.Count(i => i.Estado == EstadosInsumo.Cerrado);
            var abiertos = todosInsumos.Count(i => i.Estado == EstadosInsumo.Abierto);
            var disponibles = cerrados + abiertos;
            var restante = todosInsumos
                .Where(i => i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto)
                .Sum(i => i.CantidadRestante);

            var lotesVm = (tipo.Lotes ?? Enumerable.Empty<LoteInsumo>())
                .OrderByDescending(l => l.FechaIngreso)
                .ThenByDescending(l => l.IdLote)
                .Select(l =>
                {
                    var insLote = l.Insumos ?? Enumerable.Empty<Insumo>();
                    var activos = insLote.Count(i => i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto);
                    var vencido = l.FechaVencimiento.HasValue && l.FechaVencimiento.Value < hoy;
                    var proximo = l.FechaVencimiento.HasValue && l.FechaVencimiento.Value >= hoy && l.FechaVencimiento.Value <= hoy.AddDays(30);
                    return new LoteResumenVm
                    {
                        IdLote = l.IdLote,
                        NroLote = l.NroLote,
                        IdTipoInsumo = tipo.IdTipoInsumo,
                        TipoInsumoNombre = tipo.Nombre,
                        Marca = tipo.Marca,
                        UnidadMedida = tipo.UnidadMedida,
                        IdCompra = l.IdCompra,
                        Proveedor = l.Compra?.Proveedor,
                        Comprobante = l.Compra?.Comprobante,
                        FechaCompra = l.Compra?.FechaCompra ?? l.FechaIngreso,
                        FechaIngreso = l.FechaIngreso,
                        FechaVencimiento = l.FechaVencimiento,
                        CantidadEnvases = l.CantidadEnvases,
                        CostoUnitario = l.CostoUnitario,
                        EnvasesActivos = activos,
                        CantidadRestanteTotal = insLote
                            .Where(i => i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto)
                            .Sum(i => i.CantidadRestante),
                        EstaVencido = vencido,
                        ProximoAVencer = proximo
                    };
                })
                .ToList();

            return new TipoInsumoDetalleVm
            {
                TipoInsumo = tipo,
                EnvasesCerrados = cerrados,
                EnvasesAbiertos = abiertos,
                EnvasesDisponibles = disponibles,
                CantidadTotalRestante = restante,
                BajoStock = disponibles <= tipo.StockMinimo,
                Lotes = lotesVm
            };
        }

        public async Task<ServiceResult<TipoInsumo>> CrearConAuditoriaAsync(TipoInsumo tipo, int? idUsuario)
        {
            tipo.Nombre = (tipo.Nombre ?? string.Empty).Trim();
            tipo.Marca = string.IsNullOrWhiteSpace(tipo.Marca) ? null : tipo.Marca.Trim();
            tipo.UnidadMedida = (tipo.UnidadMedida ?? string.Empty).Trim();
            tipo.EstadoTipoInsumo = string.IsNullOrWhiteSpace(tipo.EstadoTipoInsumo)
                ? EstadosRegistro.Activo
                : tipo.EstadoTipoInsumo.Trim();

            if (string.IsNullOrWhiteSpace(tipo.Nombre) ||
                string.IsNullOrWhiteSpace(tipo.UnidadMedida) ||
                tipo.ContenidoNeto <= 0 ||
                tipo.StockMinimo <= 0)
            {
                return ServiceResult<TipoInsumo>.Fail("Por favor, complete todos los datos obligatorios correctamente.");
            }

            if (tipo.EstadoTipoInsumo != EstadosRegistro.Activo && tipo.EstadoTipoInsumo != EstadosRegistro.Inactivo)
                return ServiceResult<TipoInsumo>.Fail("El estado indicado no es válido.");

            if (await ExisteDuplicadoAsync(tipo.Nombre, tipo.Marca, tipo.ContenidoNeto))
            {
                return ServiceResult<TipoInsumo>.Fail(
                    "Ya existe un producto registrado con estas características en el catálogo. Utilice el existente o modifique los datos.");
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                _context.TiposInsumo.Add(tipo);
                await _context.SaveChangesAsync();

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Alta",
                    "TipoInsumo",
                    ResultadosAuditoria.Exito,
                    $"Alta de tipo de insumo #{tipo.IdTipoInsumo}: {tipo.Nombre} ({tipo.Marca ?? "Sin marca"}, {tipo.ContenidoNeto:0.###} {tipo.UnidadMedida}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<TipoInsumo>.Ok(tipo, "Tipo de insumo registrado correctamente.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<TipoInsumo>.Fail($"No se pudo registrar el tipo de insumo: {ex.Message}");
            }
        }

        public async Task<ServiceResult<TipoInsumo>> ActualizarConAuditoriaAsync(TipoInsumo tipo, int? idUsuario)
        {
            var existente = await _context.TiposInsumo.FindAsync(tipo.IdTipoInsumo);
            if (existente == null)
                return ServiceResult<TipoInsumo>.Fail("El tipo de insumo no existe.");

            var nombre = (tipo.Nombre ?? string.Empty).Trim();
            var marca = string.IsNullOrWhiteSpace(tipo.Marca) ? null : tipo.Marca.Trim();
            var unidad = (tipo.UnidadMedida ?? string.Empty).Trim();
            var estado = string.IsNullOrWhiteSpace(tipo.EstadoTipoInsumo)
                ? existente.EstadoTipoInsumo
                : tipo.EstadoTipoInsumo.Trim();

            if (string.IsNullOrWhiteSpace(nombre) ||
                string.IsNullOrWhiteSpace(unidad) ||
                tipo.ContenidoNeto <= 0 ||
                tipo.StockMinimo <= 0)
            {
                return ServiceResult<TipoInsumo>.Fail("Por favor, complete todos los datos obligatorios correctamente.");
            }

            if (estado != EstadosRegistro.Activo && estado != EstadosRegistro.Inactivo)
                return ServiceResult<TipoInsumo>.Fail("El estado indicado no es válido.");

            if (await ExisteDuplicadoAsync(nombre, marca, tipo.ContenidoNeto, tipo.IdTipoInsumo))
            {
                return ServiceResult<TipoInsumo>.Fail(
                    "Ya existe un producto registrado con estas características en el catálogo.");
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                existente.Nombre = nombre;
                existente.Marca = marca;
                existente.UnidadMedida = unidad;
                existente.ContenidoNeto = tipo.ContenidoNeto;
                existente.StockMinimo = tipo.StockMinimo;
                existente.EstadoTipoInsumo = estado;

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Modificacion",
                    "TipoInsumo",
                    ResultadosAuditoria.Exito,
                    $"Modificación de tipo de insumo #{existente.IdTipoInsumo}: {existente.Nombre} ({existente.EstadoTipoInsumo}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<TipoInsumo>.Ok(existente, "Tipo de insumo actualizado correctamente.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<TipoInsumo>.Fail($"No se pudo actualizar el tipo de insumo: {ex.Message}");
            }
        }

        public async Task<ServiceResult> CambiarEstadoAsync(int id, string nuevoEstado, int? idUsuario)
        {
            if (nuevoEstado != EstadosRegistro.Activo && nuevoEstado != EstadosRegistro.Inactivo)
                return ServiceResult.Fail("Estado de tipo de insumo inválido.");

            var tipo = await _context.TiposInsumo.FindAsync(id);
            if (tipo == null)
                return ServiceResult.Fail("El tipo de insumo no existe.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                tipo.EstadoTipoInsumo = nuevoEstado;
                var accion = nuevoEstado == EstadosRegistro.Inactivo ? "Baja" : "Reactivacion";

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    accion,
                    "TipoInsumo",
                    ResultadosAuditoria.Exito,
                    $"{accion} de tipo de insumo #{tipo.IdTipoInsumo}: {tipo.Nombre}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                var msg = nuevoEstado == EstadosRegistro.Inactivo
                    ? "Tipo de insumo dado de baja correctamente."
                    : "Tipo de insumo reactivado correctamente.";
                return ServiceResult.Ok(msg);
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail($"No se pudo actualizar el estado del tipo de insumo: {ex.Message}");
            }
        }
    }
}

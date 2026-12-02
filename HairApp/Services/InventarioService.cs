using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    /// <summary>
    /// Lógica transaccional del Subsistema de Gestión de Inventario (modelo 2026):
    /// Compras, LoteInsumo, Insumo físico, MovimientoInventario y Existencias.
    /// </summary>
    public class InventarioService
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditoriaService _auditoriaService;

        public InventarioService(ApplicationDbContext context, AuditoriaService auditoriaService)
        {
            _context = context;
            _auditoriaService = auditoriaService;
        }

        private static string? TrimOrNull(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        // ==================================================================
        // 1. COMPRAS
        // ==================================================================
        public async Task<List<Compra>> ConsultarComprasAsync(
            string? search = null,
            DateOnly? fechaDesde = null,
            DateOnly? fechaHasta = null)
        {
            var query = _context.Compras
                .AsNoTracking()
                .Include(c => c.Lotes!)
                .ThenInclude(l => l.TipoInsumo)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                var esId = int.TryParse(search.Trim(), out var idBuscado);
                query = query.Where(c =>
                    (esId && c.IdCompra == idBuscado) ||
                    (c.Proveedor != null && c.Proveedor.ToLower().Contains(term)) ||
                    (c.Comprobante != null && c.Comprobante.ToLower().Contains(term)));
            }

            if (fechaDesde.HasValue)
                query = query.Where(c => c.FechaCompra >= fechaDesde.Value);

            if (fechaHasta.HasValue)
                query = query.Where(c => c.FechaCompra <= fechaHasta.Value);

            return await query
                .OrderByDescending(c => c.FechaCompra)
                .ThenByDescending(c => c.IdCompra)
                .ToListAsync();
        }

        public async Task<Compra?> ObtenerCompraPorIdAsync(int idCompra)
        {
            return await _context.Compras
                .AsNoTracking()
                .Include(c => c.Lotes!)
                .ThenInclude(l => l.TipoInsumo)
                .Include(c => c.Lotes!)
                .ThenInclude(l => l.Insumos)
                .FirstOrDefaultAsync(c => c.IdCompra == idCompra);
        }

        public async Task<ServiceResult<Compra>> RegistrarCompraAsync(RegistrarCompraDto dto, int idUsuario)
        {
            if (idUsuario <= 0)
                return ServiceResult<Compra>.Fail("No se pudo identificar al usuario responsable.");

            if (dto.FechaCompra == default)
                return ServiceResult<Compra>.Fail("La fecha de compra es obligatoria.");

            if (dto.Total <= 0)
                return ServiceResult<Compra>.Fail("El total de la compra debe ser mayor a 0.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var compra = new Compra
                {
                    FechaCompra = dto.FechaCompra,
                    Proveedor = TrimOrNull(dto.Proveedor),
                    Comprobante = TrimOrNull(dto.Comprobante),
                    Total = dto.Total
                };

                _context.Compras.Add(compra);
                await _context.SaveChangesAsync();

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Alta",
                    "Compra",
                    ResultadosAuditoria.Exito,
                    $"Compra #{compra.IdCompra} registrada (Proveedor: {compra.Proveedor ?? "N/D"}, Total: ${compra.Total:N2}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Compra>.Ok(compra, $"Compra #{compra.IdCompra} registrada correctamente.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Compra>.Fail($"No se pudo registrar la compra: {ex.Message}");
            }
        }

        // ==================================================================
        // 2. LOTES (con generación automática de envases Insumo)
        // ==================================================================
        public async Task<List<LoteResumenVm>> BuscarLotesAsync(
            string? search = null,
            int? idTipoInsumo = null,
            DateOnly? vencimientoDesde = null,
            DateOnly? vencimientoHasta = null,
            string? proveedor = null)
        {
            var query = _context.LotesInsumo
                .AsNoTracking()
                .Include(l => l.TipoInsumo)
                .Include(l => l.Compra)
                .Include(l => l.Insumos)
                .AsQueryable();

            if (idTipoInsumo.HasValue && idTipoInsumo.Value > 0)
                query = query.Where(l => l.IdTipoInsumo == idTipoInsumo.Value);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                var esId = int.TryParse(search.Trim(), out var idBuscado);
                query = query.Where(l =>
                    (esId && l.IdLote == idBuscado) ||
                    (l.NroLote != null && l.NroLote.ToLower().Contains(term)) ||
                    l.TipoInsumo!.Nombre.ToLower().Contains(term) ||
                    (l.TipoInsumo.Marca != null && l.TipoInsumo.Marca.ToLower().Contains(term)) ||
                    (l.Compra!.Proveedor != null && l.Compra.Proveedor.ToLower().Contains(term)) ||
                    (l.Compra.Comprobante != null && l.Compra.Comprobante.ToLower().Contains(term)));
            }

            if (!string.IsNullOrWhiteSpace(proveedor))
            {
                var prov = proveedor.Trim().ToLower();
                query = query.Where(l => l.Compra!.Proveedor != null && l.Compra.Proveedor.ToLower().Contains(prov));
            }

            if (vencimientoDesde.HasValue)
                query = query.Where(l => l.FechaVencimiento.HasValue && l.FechaVencimiento.Value >= vencimientoDesde.Value);

            if (vencimientoHasta.HasValue)
                query = query.Where(l => l.FechaVencimiento.HasValue && l.FechaVencimiento.Value <= vencimientoHasta.Value);

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var lotes = await query
                .OrderByDescending(l => l.FechaIngreso)
                .ThenByDescending(l => l.IdLote)
                .ToListAsync();

            return lotes.Select(l =>
            {
                var insumos = l.Insumos ?? Enumerable.Empty<Insumo>();
                var activos = insumos.Where(i => i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto).ToList();
                var vencido = l.FechaVencimiento.HasValue && l.FechaVencimiento.Value < hoy;
                var proximo = l.FechaVencimiento.HasValue && l.FechaVencimiento.Value >= hoy && l.FechaVencimiento.Value <= hoy.AddDays(30);

                return new LoteResumenVm
                {
                    IdLote = l.IdLote,
                    NroLote = l.NroLote,
                    IdTipoInsumo = l.IdTipoInsumo,
                    TipoInsumoNombre = l.TipoInsumo?.Nombre ?? string.Empty,
                    Marca = l.TipoInsumo?.Marca,
                    UnidadMedida = l.TipoInsumo?.UnidadMedida ?? string.Empty,
                    IdCompra = l.IdCompra,
                    Proveedor = l.Compra?.Proveedor,
                    Comprobante = l.Compra?.Comprobante,
                    FechaCompra = l.Compra?.FechaCompra ?? l.FechaIngreso,
                    FechaIngreso = l.FechaIngreso,
                    FechaVencimiento = l.FechaVencimiento,
                    CantidadEnvases = l.CantidadEnvases,
                    CostoUnitario = l.CostoUnitario,
                    EnvasesActivos = activos.Count,
                    CantidadRestanteTotal = activos.Sum(i => i.CantidadRestante),
                    EstaVencido = vencido,
                    ProximoAVencer = proximo
                };
            }).ToList();
        }

        public async Task<LoteInsumo?> ObtenerLotePorIdAsync(int idLote)
        {
            return await _context.LotesInsumo
                .AsNoTracking()
                .Include(l => l.TipoInsumo)
                .Include(l => l.Compra)
                .Include(l => l.Insumos!)
                .ThenInclude(i => i.Movimientos)
                .FirstOrDefaultAsync(l => l.IdLote == idLote);
        }

        public async Task<ServiceResult<LoteInsumo>> RegistrarIngresoLoteAsync(RegistrarLoteDto dto, int idUsuario)
        {
            if (idUsuario <= 0)
                return ServiceResult<LoteInsumo>.Fail("No se pudo identificar al usuario responsable.");

            var tipo = await _context.TiposInsumo.FirstOrDefaultAsync(t => t.IdTipoInsumo == dto.IdTipoInsumo);
            if (tipo == null || tipo.EstadoTipoInsumo != EstadosRegistro.Activo)
                return ServiceResult<LoteInsumo>.Fail("El tipo de insumo seleccionado no existe o está inactivo.");

            if (dto.CantidadEnvases <= 0 || dto.CantidadEnvases > 10000)
                return ServiceResult<LoteInsumo>.Fail("La cantidad de envases debe ser mayor a 0.");

            if (dto.CostoUnitario <= 0)
                return ServiceResult<LoteInsumo>.Fail("El costo unitario debe ser mayor a 0.");

            if (dto.FechaIngreso == default)
                return ServiceResult<LoteInsumo>.Fail("La fecha de ingreso es obligatoria.");

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            if (dto.FechaVencimiento.HasValue && (dto.FechaVencimiento.Value <= dto.FechaIngreso || dto.FechaVencimiento.Value <= hoy))
            {
                return ServiceResult<LoteInsumo>.Fail(
                    "No se puede ingresar un lote vencido: la fecha de vencimiento debe ser posterior a la fecha de ingreso y a la fecha actual.");
            }

            if (dto.UsarCompraExistente)
            {
                if (!dto.IdCompraExistente.HasValue || !await _context.Compras.AnyAsync(c => c.IdCompra == dto.IdCompraExistente.Value))
                    return ServiceResult<LoteInsumo>.Fail("La compra seleccionada no existe.");
            }
            else
            {
                if (dto.FechaCompra == default)
                    return ServiceResult<LoteInsumo>.Fail("La fecha de compra es obligatoria.");

                var totalCalculado = dto.TotalCompra ?? (dto.CantidadEnvases * dto.CostoUnitario);
                if (totalCalculado <= 0)
                    return ServiceResult<LoteInsumo>.Fail("El total de la compra debe ser mayor a 0.");
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                int idCompra;
                if (dto.UsarCompraExistente)
                {
                    idCompra = dto.IdCompraExistente!.Value;
                }
                else
                {
                    var compra = new Compra
                    {
                        FechaCompra = dto.FechaCompra,
                        Proveedor = TrimOrNull(dto.Proveedor),
                        Comprobante = TrimOrNull(dto.Comprobante),
                        Total = dto.TotalCompra ?? (dto.CantidadEnvases * dto.CostoUnitario)
                    };
                    _context.Compras.Add(compra);
                    await _context.SaveChangesAsync();
                    idCompra = compra.IdCompra;
                }

                var lote = new LoteInsumo
                {
                    IdTipoInsumo = tipo.IdTipoInsumo,
                    IdCompra = idCompra,
                    NroLote = TrimOrNull(dto.NroLote),
                    FechaIngreso = dto.FechaIngreso,
                    FechaVencimiento = dto.FechaVencimiento,
                    CantidadEnvases = dto.CantidadEnvases,
                    CostoUnitario = dto.CostoUnitario
                };
                _context.LotesInsumo.Add(lote);
                await _context.SaveChangesAsync();

                var insumos = new List<Insumo>(dto.CantidadEnvases);
                for (var i = 0; i < dto.CantidadEnvases; i++)
                {
                    insumos.Add(new Insumo
                    {
                        IdLote = lote.IdLote,
                        FechaApertura = null,
                        CantidadRestante = tipo.ContenidoNeto,
                        Estado = EstadosInsumo.Cerrado
                    });
                }
                _context.Insumos.AddRange(insumos);
                await _context.SaveChangesAsync();

                var etiquetaLote = string.IsNullOrWhiteSpace(lote.NroLote) ? $"#{lote.IdLote}" : lote.NroLote;
                var ahoraUtc = DateTime.UtcNow;
                var movimientos = insumos.Select(ins => new MovimientoInventario
                {
                    IdInsumo = ins.IdInsumo,
                    IdUsuario = idUsuario,
                    Fecha = ahoraUtc,
                    TipoMovimiento = TiposMovimientoInventario.Ingreso,
                    Cantidad = tipo.ContenidoNeto,
                    Motivo = $"Ingreso de lote {etiquetaLote} ({tipo.Nombre})"
                }).ToList();
                _context.MovimientosInventario.AddRange(movimientos);

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Alta",
                    "LoteInsumo",
                    ResultadosAuditoria.Exito,
                    $"Lote #{lote.IdLote} ({tipo.Nombre}): {dto.CantidadEnvases} envases generados (Compra #{idCompra}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<LoteInsumo>.Ok(
                    lote,
                    $"Lote #{lote.IdLote} registrado correctamente con {dto.CantidadEnvases} envases físicos.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<LoteInsumo>.Fail($"No se pudo registrar el ingreso del lote: {ex.Message}");
            }
        }

        public async Task<ServiceResult<LoteInsumo>> ModificarLoteAsync(ModificarLoteDto dto, int idUsuario)
        {
            if (idUsuario <= 0)
                return ServiceResult<LoteInsumo>.Fail("No se pudo identificar al usuario responsable.");

            var lote = await _context.LotesInsumo.FindAsync(dto.IdLote);
            if (lote == null)
                return ServiceResult<LoteInsumo>.Fail("El lote seleccionado no existe.");

            if (dto.CostoUnitario <= 0)
                return ServiceResult<LoteInsumo>.Fail("El costo unitario debe ser mayor a 0.");

            if (dto.FechaVencimiento.HasValue && dto.FechaVencimiento.Value <= lote.FechaIngreso)
                return ServiceResult<LoteInsumo>.Fail("La fecha de vencimiento debe ser posterior a la fecha de ingreso del lote.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                lote.NroLote = TrimOrNull(dto.NroLote);
                lote.FechaVencimiento = dto.FechaVencimiento;
                lote.CostoUnitario = dto.CostoUnitario;

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Modificacion",
                    "LoteInsumo",
                    ResultadosAuditoria.Exito,
                    $"Modificación de lote #{lote.IdLote} (NroLote: {lote.NroLote ?? "S/N"}, Costo: ${lote.CostoUnitario:N2}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<LoteInsumo>.Ok(lote, $"Lote #{lote.IdLote} actualizado correctamente.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<LoteInsumo>.Fail($"No se pudo modificar el lote: {ex.Message}");
            }
        }

        public async Task<ServiceResult> DarDeBajaLoteAsync(int idLote, string motivo, int idUsuario)
        {
            if (idUsuario <= 0)
                return ServiceResult.Fail("No se pudo identificar al usuario responsable.");

            if (string.IsNullOrWhiteSpace(motivo))
                return ServiceResult.Fail("Debe indicar un motivo para dar de baja el lote.");

            var lote = await _context.LotesInsumo
                .Include(l => l.Insumos)
                .FirstOrDefaultAsync(l => l.IdLote == idLote);

            if (lote == null)
                return ServiceResult.Fail("El lote seleccionado no existe.");

            var activos = (lote.Insumos ?? Enumerable.Empty<Insumo>())
                .Where(i => i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto)
                .ToList();

            if (activos.Count == 0)
                return ServiceResult.Fail("El lote no posee envases disponibles para dar de baja.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var ahoraUtc = DateTime.UtcNow;
                var motivoLimpio = motivo.Trim();
                foreach (var insumo in activos)
                {
                    var saldoPrevio = insumo.CantidadRestante;
                    insumo.CantidadRestante = 0;
                    insumo.Estado = EstadosInsumo.Inactivo;

                    _context.MovimientosInventario.Add(new MovimientoInventario
                    {
                        IdInsumo = insumo.IdInsumo,
                        IdUsuario = idUsuario,
                        Fecha = ahoraUtc,
                        TipoMovimiento = TiposMovimientoInventario.Baja,
                        Cantidad = saldoPrevio,
                        Motivo = $"Baja de lote #{lote.IdLote}: {motivoLimpio}"
                    });
                }

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Baja",
                    "LoteInsumo",
                    ResultadosAuditoria.Exito,
                    $"Baja lógica de lote #{lote.IdLote} ({activos.Count} envases inhabilitados). Motivo: {motivoLimpio}");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult.Ok($"Se dieron de baja {activos.Count} envases del lote #{lote.IdLote}.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail($"No se pudo dar de baja el lote: {ex.Message}");
            }
        }

        // ==================================================================
        // 3. INSUMOS FÍSICOS INDIVIDUALES
        // ==================================================================
        public async Task<List<InsumoResumenVm>> BuscarInsumosAsync(
            string? search = null,
            int? idTipoInsumo = null,
            int? idLote = null,
            string? estado = null,
            bool soloSinStock = false,
            bool soloPorVencer = false)
        {
            var query = _context.Insumos
                .AsNoTracking()
                .Include(i => i.Lote!)
                .ThenInclude(l => l.TipoInsumo)
                .Include(i => i.Lote!)
                .ThenInclude(l => l.Compra)
                .AsQueryable();

            if (idTipoInsumo.HasValue && idTipoInsumo.Value > 0)
                query = query.Where(i => i.Lote!.IdTipoInsumo == idTipoInsumo.Value);

            if (idLote.HasValue && idLote.Value > 0)
                query = query.Where(i => i.IdLote == idLote.Value);

            if (!string.IsNullOrWhiteSpace(estado) && !string.Equals(estado, "Todos", StringComparison.OrdinalIgnoreCase))
                query = query.Where(i => i.Estado == estado);

            if (soloSinStock)
                query = query.Where(i => i.CantidadRestante <= 0 || i.Estado == EstadosInsumo.Agotado);

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            if (soloPorVencer)
            {
                var limite = hoy.AddDays(30);
                query = query.Where(i =>
                    i.Lote!.FechaVencimiento.HasValue &&
                    i.Lote.FechaVencimiento.Value <= limite &&
                    (i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                var esId = int.TryParse(search.Trim(), out var idBuscado);
                query = query.Where(i =>
                    (esId && (i.IdInsumo == idBuscado || i.IdLote == idBuscado)) ||
                    i.Lote!.TipoInsumo!.Nombre.ToLower().Contains(term) ||
                    (i.Lote.TipoInsumo.Marca != null && i.Lote.TipoInsumo.Marca.ToLower().Contains(term)) ||
                    i.Lote.TipoInsumo.UnidadMedida.ToLower().Contains(term) ||
                    (i.Lote.NroLote != null && i.Lote.NroLote.ToLower().Contains(term)) ||
                    i.Estado.ToLower().Contains(term));
            }

            var insumos = await query
                .OrderByDescending(i => i.IdInsumo)
                .ToListAsync();

            return insumos.Select(i =>
            {
                var vencimiento = i.Lote?.FechaVencimiento;
                var vencido = vencimiento.HasValue && vencimiento.Value < hoy;
                var proximo = vencimiento.HasValue && vencimiento.Value >= hoy && vencimiento.Value <= hoy.AddDays(30);
                return new InsumoResumenVm
                {
                    IdInsumo = i.IdInsumo,
                    IdLote = i.IdLote,
                    NroLote = i.Lote?.NroLote,
                    IdTipoInsumo = i.Lote?.IdTipoInsumo ?? 0,
                    TipoInsumoNombre = i.Lote?.TipoInsumo?.Nombre ?? string.Empty,
                    Marca = i.Lote?.TipoInsumo?.Marca,
                    UnidadMedida = i.Lote?.TipoInsumo?.UnidadMedida ?? string.Empty,
                    ContenidoNeto = i.Lote?.TipoInsumo?.ContenidoNeto ?? 0,
                    FechaIngreso = i.Lote?.FechaIngreso ?? hoy,
                    FechaVencimiento = vencimiento,
                    FechaApertura = i.FechaApertura,
                    CantidadRestante = i.CantidadRestante,
                    Estado = i.Estado,
                    Proveedor = i.Lote?.Compra?.Proveedor,
                    Comprobante = i.Lote?.Compra?.Comprobante,
                    Vencido = vencido,
                    ProximoAVencer = proximo
                };
            }).ToList();
        }

        public async Task<Insumo?> ObtenerInsumoPorIdAsync(int idInsumo)
        {
            return await _context.Insumos
                .AsNoTracking()
                .Include(i => i.Lote!)
                .ThenInclude(l => l.TipoInsumo)
                .Include(i => i.Lote!)
                .ThenInclude(l => l.Compra)
                .Include(i => i.Movimientos!)
                .ThenInclude(m => m.Usuario)
                .FirstOrDefaultAsync(i => i.IdInsumo == idInsumo);
        }

        public async Task<List<string>> ObtenerServiciosAsociadosATipoAsync(int idTipoInsumo)
        {
            return await _context.ServicioInsumo
                .AsNoTracking()
                .Where(si => si.Id_TipoInsumo == idTipoInsumo && si.Servicio!.Estado == EstadosRegistro.Activo)
                .Select(si => si.Servicio!.Nombre)
                .Distinct()
                .OrderBy(n => n)
                .ToListAsync();
        }

        /// <summary>
        /// CU "Dar de alta insumo": registra en una única transacción una Compra,
        /// un LoteInsumo con cantidad_envases = 1, el Insumo físico y su movimiento inicial.
        /// </summary>
        public async Task<ServiceResult<Insumo>> DarAltaInsumoIndividualAsync(AltaInsumoIndividualDto dto, int idUsuario)
        {
            if (idUsuario <= 0)
                return ServiceResult<Insumo>.Fail("No se pudo identificar al usuario responsable.");

            var tipo = await _context.TiposInsumo.FirstOrDefaultAsync(t => t.IdTipoInsumo == dto.IdTipoInsumo);
            if (tipo == null || tipo.EstadoTipoInsumo != EstadosRegistro.Activo)
                return ServiceResult<Insumo>.Fail("El tipo de insumo seleccionado no existe o está inactivo.");

            if (dto.CantidadRestante <= 0 || dto.CantidadRestante > tipo.ContenidoNeto)
            {
                return ServiceResult<Insumo>.Fail(
                    $"La cantidad restante debe ser mayor a 0 y no superar el contenido neto ({tipo.ContenidoNeto:0.###} {tipo.UnidadMedida}).");
            }

            if (dto.CostoUnitario <= 0)
                return ServiceResult<Insumo>.Fail("El costo unitario debe ser mayor a 0.");

            if (dto.FechaIngreso == default || dto.FechaCompra == default)
                return ServiceResult<Insumo>.Fail("Las fechas de compra e ingreso son obligatorias.");

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            if (dto.FechaVencimiento.HasValue && (dto.FechaVencimiento.Value <= dto.FechaIngreso || dto.FechaVencimiento.Value <= hoy))
                return ServiceResult<Insumo>.Fail("La fecha de vencimiento debe ser posterior a la fecha de ingreso y a la fecha actual.");

            if (dto.FechaApertura.HasValue && dto.FechaApertura.Value > hoy)
                return ServiceResult<Insumo>.Fail("La fecha de apertura no puede ser futura.");

            string estadoInicial;
            DateOnly? fechaApertura = dto.FechaApertura;
            if (!string.IsNullOrWhiteSpace(dto.Estado))
            {
                if (dto.Estado != EstadosInsumo.Cerrado && dto.Estado != EstadosInsumo.Abierto)
                    return ServiceResult<Insumo>.Fail("Para el alta individual el estado inicial debe ser Cerrado o Abierto.");
                estadoInicial = dto.Estado;
            }
            else
            {
                estadoInicial = (dto.FechaApertura.HasValue || dto.CantidadRestante < tipo.ContenidoNeto)
                    ? EstadosInsumo.Abierto
                    : EstadosInsumo.Cerrado;
            }

            if (estadoInicial == EstadosInsumo.Abierto && !fechaApertura.HasValue)
                fechaApertura = dto.FechaIngreso;

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var compra = new Compra
                {
                    FechaCompra = dto.FechaCompra,
                    Comprobante = TrimOrNull(dto.Comprobante),
                    Proveedor = TrimOrNull(dto.Proveedor),
                    Total = dto.CostoUnitario
                };
                _context.Compras.Add(compra);
                await _context.SaveChangesAsync();

                var lote = new LoteInsumo
                {
                    IdTipoInsumo = tipo.IdTipoInsumo,
                    IdCompra = compra.IdCompra,
                    NroLote = TrimOrNull(dto.NroLote),
                    FechaIngreso = dto.FechaIngreso,
                    FechaVencimiento = dto.FechaVencimiento,
                    CantidadEnvases = 1,
                    CostoUnitario = dto.CostoUnitario
                };
                _context.LotesInsumo.Add(lote);
                await _context.SaveChangesAsync();

                var insumo = new Insumo
                {
                    IdLote = lote.IdLote,
                    FechaApertura = fechaApertura,
                    CantidadRestante = dto.CantidadRestante,
                    Estado = estadoInicial
                };
                _context.Insumos.Add(insumo);
                await _context.SaveChangesAsync();

                _context.MovimientosInventario.Add(new MovimientoInventario
                {
                    IdInsumo = insumo.IdInsumo,
                    IdUsuario = idUsuario,
                    Fecha = DateTime.UtcNow,
                    TipoMovimiento = TiposMovimientoInventario.Ingreso,
                    Cantidad = dto.CantidadRestante,
                    Motivo = TrimOrNull(dto.Motivo) ?? $"Alta individual de insumo ({tipo.Nombre})"
                });

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Alta",
                    "Insumo",
                    ResultadosAuditoria.Exito,
                    $"Alta individual: Insumo #{insumo.IdInsumo}, Lote #{lote.IdLote} (1 envase), Compra #{compra.IdCompra} ({tipo.Nombre}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Insumo>.Ok(insumo, "Insumo registrado correctamente en el inventario.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Insumo>.Fail($"No se pudo registrar el insumo: {ex.Message}");
            }
        }

        public async Task<ServiceResult> AbrirInsumoAsync(int idInsumo, DateOnly? fechaApertura, int idUsuario)
        {
            if (idUsuario <= 0)
                return ServiceResult.Fail("No se pudo identificar al usuario responsable.");

            var insumo = await _context.Insumos.FindAsync(idInsumo);
            if (insumo == null)
                return ServiceResult.Fail("El insumo seleccionado no existe.");

            if (insumo.Estado == EstadosInsumo.Inactivo || insumo.Estado == EstadosInsumo.Agotado)
                return ServiceResult.Fail($"No se puede abrir un insumo en estado '{insumo.Estado}'.");

            if (insumo.Estado == EstadosInsumo.Abierto)
                return ServiceResult.Fail("El insumo ya se encuentra abierto.");

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var fecha = fechaApertura ?? hoy;
            if (fecha > hoy)
                return ServiceResult.Fail("La fecha de apertura no puede ser futura.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                insumo.Estado = EstadosInsumo.Abierto;
                insumo.FechaApertura = fecha;

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Modificacion",
                    "Insumo",
                    ResultadosAuditoria.Exito,
                    $"Apertura de insumo #{insumo.IdInsumo} en fecha {fecha:yyyy-MM-dd}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult.Ok($"Insumo #{insumo.IdInsumo} marcado como abierto.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail($"No se pudo abrir el insumo: {ex.Message}");
            }
        }

        public async Task<ServiceResult<Insumo>> ModificarInsumoAsync(ModificarInsumoDto dto, int idUsuario)
        {
            if (idUsuario <= 0)
                return ServiceResult<Insumo>.Fail("No se pudo identificar al usuario responsable.");

            var insumo = await _context.Insumos
                .Include(i => i.Lote!)
                .ThenInclude(l => l.TipoInsumo)
                .FirstOrDefaultAsync(i => i.IdInsumo == dto.IdInsumo);

            if (insumo == null)
                return ServiceResult<Insumo>.Fail("El insumo seleccionado no existe.");

            if (!EstadosInsumo.Todos.Contains(dto.Estado))
                return ServiceResult<Insumo>.Fail("El estado seleccionado no es válido.");

            var contenidoNeto = insumo.Lote!.TipoInsumo!.ContenidoNeto;
            if (dto.CantidadRestante < 0 || dto.CantidadRestante > contenidoNeto)
            {
                return ServiceResult<Insumo>.Fail(
                    $"La cantidad restante debe estar entre 0 y {contenidoNeto:0.###} {insumo.Lote.TipoInsumo.UnidadMedida}.");
            }

            if (dto.FechaApertura.HasValue && dto.FechaApertura.Value > DateOnly.FromDateTime(DateTime.Today))
                return ServiceResult<Insumo>.Fail("La fecha de apertura no puede ser futura.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var diferencia = dto.CantidadRestante - insumo.CantidadRestante;
                if (diferencia != 0)
                {
                    _context.MovimientosInventario.Add(new MovimientoInventario
                    {
                        IdInsumo = insumo.IdInsumo,
                        IdUsuario = idUsuario,
                        Fecha = DateTime.UtcNow,
                        TipoMovimiento = diferencia > 0
                            ? TiposMovimientoInventario.AjustePositivo
                            : TiposMovimientoInventario.AjusteNegativo,
                        Cantidad = Math.Abs(diferencia),
                        Motivo = TrimOrNull(dto.MotivoAjuste) ?? "Ajuste por modificación de insumo"
                    });
                }

                insumo.FechaApertura = dto.FechaApertura;
                insumo.CantidadRestante = dto.CantidadRestante;
                insumo.Estado = dto.Estado != EstadosInsumo.Inactivo && dto.CantidadRestante == 0
                    ? EstadosInsumo.Agotado
                    : dto.Estado;

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "Modificacion",
                    "Insumo",
                    ResultadosAuditoria.Exito,
                    $"Modificación de insumo #{insumo.IdInsumo} (Estado: {insumo.Estado}, Restante: {insumo.CantidadRestante:0.###}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Insumo>.Ok(insumo, $"Insumo #{insumo.IdInsumo} actualizado correctamente.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Insumo>.Fail($"No se pudo modificar el insumo: {ex.Message}");
            }
        }

        public async Task<ServiceResult> DarDeBajaInsumoAsync(int idInsumo, string motivo, int idUsuario)
        {
            var res = await RegistrarMovimientoAsync(new RegistrarMovimientoDto
            {
                IdInsumo = idInsumo,
                TipoMovimiento = TiposMovimientoInventario.Baja,
                Cantidad = 0,
                Motivo = motivo
            }, idUsuario);

            return res.Succeeded
                ? ServiceResult.Ok($"Insumo #{idInsumo} dado de baja correctamente.")
                : ServiceResult.Fail(res.Message);
        }

        // ==================================================================
        // 4. MOVIMIENTOS Y EXISTENCIAS
        // ==================================================================
        public async Task<ServiceResult<MovimientoInventario>> RegistrarMovimientoAsync(RegistrarMovimientoDto dto, int idUsuario)
        {
            if (idUsuario <= 0)
                return ServiceResult<MovimientoInventario>.Fail("No se pudo identificar al usuario responsable.");

            var insumo = await _context.Insumos
                .Include(i => i.Lote!)
                .ThenInclude(l => l.TipoInsumo)
                .FirstOrDefaultAsync(i => i.IdInsumo == dto.IdInsumo);

            if (insumo == null)
                return ServiceResult<MovimientoInventario>.Fail("El insumo seleccionado no existe.");

            var contenidoNeto = insumo.Lote!.TipoInsumo!.ContenidoNeto;
            var unidad = insumo.Lote.TipoInsumo.UnidadMedida;
            var hoy = DateOnly.FromDateTime(DateTime.Today);
            decimal cantidadMovimiento;

            switch (dto.TipoMovimiento)
            {
                case TiposMovimientoInventario.Consumo:
                    if (insumo.Estado == EstadosInsumo.Inactivo || insumo.Estado == EstadosInsumo.Agotado)
                        return ServiceResult<MovimientoInventario>.Fail($"No se puede consumir un insumo en estado '{insumo.Estado}'.");
                    if (dto.Cantidad <= 0)
                        return ServiceResult<MovimientoInventario>.Fail("La cantidad a consumir debe ser mayor a 0.");
                    if (dto.Cantidad > insumo.CantidadRestante)
                        return ServiceResult<MovimientoInventario>.Fail(
                            $"Stock insuficiente en el envase #{insumo.IdInsumo}: disponible {insumo.CantidadRestante:0.###} {unidad}.");

                    insumo.CantidadRestante -= dto.Cantidad;
                    insumo.FechaApertura ??= hoy;
                    insumo.Estado = insumo.CantidadRestante == 0 ? EstadosInsumo.Agotado : EstadosInsumo.Abierto;
                    cantidadMovimiento = dto.Cantidad;
                    break;

                case TiposMovimientoInventario.AjusteNegativo:
                    if (insumo.Estado == EstadosInsumo.Inactivo)
                        return ServiceResult<MovimientoInventario>.Fail("No se puede ajustar un insumo dado de baja.");
                    if (dto.Cantidad <= 0)
                        return ServiceResult<MovimientoInventario>.Fail("La cantidad del ajuste debe ser mayor a 0.");
                    if (string.IsNullOrWhiteSpace(dto.Motivo))
                        return ServiceResult<MovimientoInventario>.Fail("Debe indicar un motivo para registrar un ajuste.");
                    if (dto.Cantidad > insumo.CantidadRestante)
                        return ServiceResult<MovimientoInventario>.Fail(
                            $"El ajuste supera la cantidad restante ({insumo.CantidadRestante:0.###} {unidad}).");

                    insumo.CantidadRestante -= dto.Cantidad;
                    if (insumo.CantidadRestante == 0)
                        insumo.Estado = EstadosInsumo.Agotado;
                    cantidadMovimiento = dto.Cantidad;
                    break;

                case TiposMovimientoInventario.AjustePositivo:
                    if (insumo.Estado == EstadosInsumo.Inactivo)
                        return ServiceResult<MovimientoInventario>.Fail("No se puede ajustar un insumo dado de baja.");
                    if (dto.Cantidad <= 0)
                        return ServiceResult<MovimientoInventario>.Fail("La cantidad del ajuste debe ser mayor a 0.");
                    if (string.IsNullOrWhiteSpace(dto.Motivo))
                        return ServiceResult<MovimientoInventario>.Fail("Debe indicar un motivo para registrar un ajuste.");
                    if (insumo.CantidadRestante + dto.Cantidad > contenidoNeto)
                        return ServiceResult<MovimientoInventario>.Fail(
                            $"La cantidad resultante superaría el contenido neto del envase ({contenidoNeto:0.###} {unidad}).");

                    insumo.CantidadRestante += dto.Cantidad;
                    if (insumo.Estado == EstadosInsumo.Agotado)
                        insumo.Estado = insumo.FechaApertura.HasValue ? EstadosInsumo.Abierto : EstadosInsumo.Cerrado;
                    cantidadMovimiento = dto.Cantidad;
                    break;

                case TiposMovimientoInventario.Baja:
                    if (insumo.Estado == EstadosInsumo.Inactivo)
                        return ServiceResult<MovimientoInventario>.Fail("El insumo ya se encuentra inactivo.");
                    if (string.IsNullOrWhiteSpace(dto.Motivo))
                        return ServiceResult<MovimientoInventario>.Fail("Debe indicar el motivo de la baja.");

                    cantidadMovimiento = insumo.CantidadRestante;
                    insumo.CantidadRestante = 0;
                    insumo.Estado = EstadosInsumo.Inactivo;
                    break;

                default:
                    return ServiceResult<MovimientoInventario>.Fail("El tipo de movimiento especificado no es válido.");
            }

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                var movimiento = new MovimientoInventario
                {
                    IdInsumo = insumo.IdInsumo,
                    IdUsuario = idUsuario,
                    Fecha = DateTime.UtcNow,
                    TipoMovimiento = dto.TipoMovimiento,
                    Cantidad = cantidadMovimiento,
                    Motivo = TrimOrNull(dto.Motivo) ?? $"{dto.TipoMovimiento} de insumo #{insumo.IdInsumo}"
                };

                _context.MovimientosInventario.Add(movimiento);

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    dto.TipoMovimiento == TiposMovimientoInventario.Baja ? "Baja" : "MovimientoInventario",
                    "Insumo",
                    ResultadosAuditoria.Exito,
                    $"{dto.TipoMovimiento} en insumo #{insumo.IdInsumo} ({insumo.Lote.TipoInsumo.Nombre}): {cantidadMovimiento:0.###} {unidad}. Restante: {insumo.CantidadRestante:0.###}.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<MovimientoInventario>.Ok(
                    movimiento,
                    $"Movimiento ({dto.TipoMovimiento}) registrado correctamente.");
            }
            catch (Exception ex)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<MovimientoInventario>.Fail($"No se pudo registrar el movimiento: {ex.Message}");
            }
        }

        public async Task<List<MovimientoResumenVm>> ConsultarMovimientosAsync(
            int? idInsumo = null,
            int? idTipoInsumo = null,
            string? tipoMovimiento = null,
            DateOnly? fechaDesde = null,
            DateOnly? fechaHasta = null,
            string? search = null)
        {
            var query = _context.MovimientosInventario
                .AsNoTracking()
                .Include(m => m.Usuario)
                .Include(m => m.Insumo!)
                .ThenInclude(i => i.Lote!)
                .ThenInclude(l => l.TipoInsumo)
                .AsQueryable();

            if (idInsumo.HasValue && idInsumo.Value > 0)
                query = query.Where(m => m.IdInsumo == idInsumo.Value);

            if (idTipoInsumo.HasValue && idTipoInsumo.Value > 0)
                query = query.Where(m => m.Insumo!.Lote!.IdTipoInsumo == idTipoInsumo.Value);

            if (!string.IsNullOrWhiteSpace(tipoMovimiento) && !string.Equals(tipoMovimiento, "Todos", StringComparison.OrdinalIgnoreCase))
                query = query.Where(m => m.TipoMovimiento == tipoMovimiento);

            if (fechaDesde.HasValue)
            {
                var desdeUtc = fechaDesde.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
                query = query.Where(m => m.Fecha >= desdeUtc);
            }

            if (fechaHasta.HasValue)
            {
                var hastaUtc = fechaHasta.Value.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Local).ToUniversalTime();
                query = query.Where(m => m.Fecha <= hastaUtc);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                var esId = int.TryParse(search.Trim(), out var idBuscado);
                query = query.Where(m =>
                    (esId && (m.IdMovimiento == idBuscado || m.IdInsumo == idBuscado)) ||
                    m.Insumo!.Lote!.TipoInsumo!.Nombre.ToLower().Contains(term) ||
                    (m.Insumo.Lote.NroLote != null && m.Insumo.Lote.NroLote.ToLower().Contains(term)) ||
                    (m.Motivo != null && m.Motivo.ToLower().Contains(term)) ||
                    m.Usuario!.Nombre.ToLower().Contains(term) ||
                    m.Usuario.Apellido.ToLower().Contains(term));
            }

            var movs = await query
                .OrderByDescending(m => m.Fecha)
                .ThenByDescending(m => m.IdMovimiento)
                .ToListAsync();

            return movs.Select(m => new MovimientoResumenVm
            {
                IdMovimiento = m.IdMovimiento,
                IdInsumo = m.IdInsumo,
                TipoInsumoNombre = m.Insumo?.Lote?.TipoInsumo?.Nombre ?? string.Empty,
                Marca = m.Insumo?.Lote?.TipoInsumo?.Marca,
                UnidadMedida = m.Insumo?.Lote?.TipoInsumo?.UnidadMedida ?? string.Empty,
                NroLote = m.Insumo?.Lote?.NroLote,
                UsuarioNombre = m.Usuario != null
                    ? $"{m.Usuario.Nombre} {m.Usuario.Apellido}".Trim()
                    : $"Usuario #{m.IdUsuario}",
                Fecha = m.Fecha,
                TipoMovimiento = m.TipoMovimiento,
                Cantidad = m.Cantidad,
                Motivo = m.Motivo
            }).ToList();
        }

        public async Task<List<ExistenciaTipoInsumoVm>> ConsultarExistenciasAsync(
            string? search = null,
            bool soloBajoStock = false,
            bool incluirInactivos = false)
        {
            var query = _context.TiposInsumo
                .AsNoTracking()
                .Include(t => t.Lotes!)
                .ThenInclude(l => l.Insumos)
                .AsQueryable();

            if (!incluirInactivos)
                query = query.Where(t => t.EstadoTipoInsumo == EstadosRegistro.Activo);

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(t =>
                    t.Nombre.ToLower().Contains(term) ||
                    (t.Marca != null && t.Marca.ToLower().Contains(term)) ||
                    t.UnidadMedida.ToLower().Contains(term));
            }

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var limiteVencimiento = hoy.AddDays(30);
            var tipos = await query.OrderBy(t => t.Nombre).ToListAsync();

            var resultado = tipos.Select(t =>
            {
                var lotes = t.Lotes ?? Enumerable.Empty<LoteInsumo>();
                var insumos = lotes.SelectMany(l => l.Insumos ?? Enumerable.Empty<Insumo>()).ToList();

                var cerrados = insumos.Count(i => i.Estado == EstadosInsumo.Cerrado);
                var abiertos = insumos.Count(i => i.Estado == EstadosInsumo.Abierto);
                var disponibles = cerrados + abiertos;
                var restante = insumos
                    .Where(i => i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto)
                    .Sum(i => i.CantidadRestante);

                var lotesConStock = lotes.Where(l =>
                    (l.Insumos ?? Enumerable.Empty<Insumo>())
                        .Any(i => i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto)).ToList();

                var porVencer = lotesConStock
                    .Where(l => l.FechaVencimiento.HasValue && l.FechaVencimiento.Value <= limiteVencimiento)
                    .SelectMany(l => l.Insumos ?? Enumerable.Empty<Insumo>())
                    .Count(i => i.Estado == EstadosInsumo.Cerrado || i.Estado == EstadosInsumo.Abierto);

                var proxVenc = lotesConStock
                    .Where(l => l.FechaVencimiento.HasValue)
                    .Select(l => l.FechaVencimiento!.Value)
                    .OrderBy(d => d)
                    .Cast<DateOnly?>()
                    .FirstOrDefault();

                return new ExistenciaTipoInsumoVm
                {
                    IdTipoInsumo = t.IdTipoInsumo,
                    Nombre = t.Nombre,
                    Marca = t.Marca,
                    UnidadMedida = t.UnidadMedida,
                    ContenidoNeto = t.ContenidoNeto,
                    StockMinimo = t.StockMinimo,
                    EstadoTipoInsumo = t.EstadoTipoInsumo,
                    TotalLotes = lotes.Count(),
                    EnvasesCerrados = cerrados,
                    EnvasesAbiertos = abiertos,
                    EnvasesDisponibles = disponibles,
                    EnvasesPorVencer = porVencer,
                    CantidadTotalRestante = restante,
                    BajoStock = disponibles <= t.StockMinimo,
                    ProximoVencimiento = proxVenc
                };
            }).ToList();

            if (soloBajoStock)
                resultado = resultado.Where(r => r.BajoStock).ToList();

            return resultado;
        }

        // ==================================================================
        // 5. CONSULTA DE STOCK Y CONSUMO TRANSACCIONAL PARA TURNOS
        // ==================================================================
        public async Task<Dictionary<int, decimal>> ObtenerStockDisponiblePorTiposAsync(
            IReadOnlyCollection<int> idsTiposInsumo,
            DateOnly fechaOperacion)
        {
            var idsUnicos = idsTiposInsumo.Where(id => id > 0).Distinct().ToList();
            var resultado = idsUnicos.ToDictionary(id => id, _ => 0m);
            if (idsUnicos.Count == 0)
                return resultado;

            var disponibles = await _context.Insumos
                .AsNoTracking()
                .Where(i => i.Lote != null &&
                            idsUnicos.Contains(i.Lote.IdTipoInsumo) &&
                            (i.Estado == EstadosInsumo.Abierto || i.Estado == EstadosInsumo.Cerrado) &&
                            i.CantidadRestante > 0m &&
                            (i.Lote.FechaVencimiento == null || i.Lote.FechaVencimiento >= fechaOperacion))
                .GroupBy(i => i.Lote!.IdTipoInsumo)
                .Select(g => new { IdTipoInsumo = g.Key, Total = g.Sum(x => x.CantidadRestante) })
                .ToListAsync();

            foreach (var item in disponibles)
            {
                resultado[item.IdTipoInsumo] = item.Total;
            }

            return resultado;
        }

        /// <summary>
        /// Consulta en solo lectura las existencias activas (Cerrado/Abierto) por tipo de insumo,
        /// separando stock vigente respecto de <paramref name="fechaOperacion"/> de envases vencidos.
        /// </summary>
        public async Task<Dictionary<int, StockTipoInsumoDetalleVm>> ObtenerDetalleStockPorTiposAsync(
            IReadOnlyCollection<int> idsTiposInsumo,
            DateOnly fechaOperacion)
        {
            var idsUnicos = idsTiposInsumo.Where(id => id > 0).Distinct().ToList();
            if (idsUnicos.Count == 0)
                return new Dictionary<int, StockTipoInsumoDetalleVm>();

            var tipos = await _context.TiposInsumo
                .AsNoTracking()
                .Where(t => idsUnicos.Contains(t.IdTipoInsumo))
                .ToListAsync();

            var resultado = tipos.ToDictionary(
                t => t.IdTipoInsumo,
                t => new StockTipoInsumoDetalleVm
                {
                    IdTipoInsumo = t.IdTipoInsumo,
                    Nombre = t.Nombre,
                    Marca = t.Marca,
                    UnidadMedida = t.UnidadMedida,
                    EstadoTipoInsumo = t.EstadoTipoInsumo
                });

            var envasesActivos = await _context.Insumos
                .AsNoTracking()
                .Where(i => i.Lote != null &&
                            idsUnicos.Contains(i.Lote.IdTipoInsumo) &&
                            (i.Estado == EstadosInsumo.Abierto || i.Estado == EstadosInsumo.Cerrado) &&
                            i.CantidadRestante > 0m)
                .Select(i => new
                {
                    i.Lote!.IdTipoInsumo,
                    i.CantidadRestante,
                    i.Lote.FechaVencimiento
                })
                .ToListAsync();

            foreach (var env in envasesActivos)
            {
                if (!resultado.TryGetValue(env.IdTipoInsumo, out var det))
                    continue;

                var vencido = env.FechaVencimiento.HasValue && env.FechaVencimiento.Value < fechaOperacion;
                if (vencido)
                {
                    det.StockVencido += env.CantidadRestante;
                    det.EnvasesVencidos++;
                }
                else
                {
                    det.StockVigente += env.CantidadRestante;
                    det.EnvasesVigentes++;
                }
            }

            return resultado;
        }

        /// <summary>
        /// Consume una cantidad de un TipoInsumo priorizando envases abiertos y próximos a vencer (FEFO/FIFO).
        /// Debe invocarse dentro de una transacción activa; persiste los movimientos en el DbContext sin confirmar la transacción.
        /// </summary>
        public async Task<ServiceResult<List<MovimientoInventario>>> ConsumirTipoInsumoEnTransaccionAsync(
            int idTipoInsumo,
            decimal cantidadRequerida,
            int idUsuario,
            string motivo,
            DateOnly fechaOperacion)
        {
            if (idUsuario <= 0)
                return ServiceResult<List<MovimientoInventario>>.Fail("No se pudo identificar al usuario responsable del consumo.");

            if (idTipoInsumo <= 0 || cantidadRequerida <= 0m)
                return ServiceResult<List<MovimientoInventario>>.Fail("La cantidad a consumir debe ser mayor a 0.");

            var tipo = await _context.TiposInsumo
                .AsNoTracking()
                .FirstOrDefaultAsync(t => t.IdTipoInsumo == idTipoInsumo);

            if (tipo == null)
                return ServiceResult<List<MovimientoInventario>>.Fail($"El tipo de insumo #{idTipoInsumo} no existe.");

            var candidatos = await _context.Insumos
                .Include(i => i.Lote)
                .Where(i => i.Lote != null &&
                            i.Lote.IdTipoInsumo == idTipoInsumo &&
                            (i.Estado == EstadosInsumo.Abierto || i.Estado == EstadosInsumo.Cerrado) &&
                            i.CantidadRestante > 0m &&
                            (i.Lote.FechaVencimiento == null || i.Lote.FechaVencimiento >= fechaOperacion))
                .ToListAsync();

            var ordenados = candidatos
                .OrderBy(i => i.Estado == EstadosInsumo.Abierto ? 0 : 1)
                .ThenBy(i => i.Lote!.FechaVencimiento.HasValue ? 0 : 1)
                .ThenBy(i => i.Lote!.FechaVencimiento ?? DateOnly.MaxValue)
                .ThenBy(i => i.Lote!.FechaIngreso)
                .ThenBy(i => i.IdInsumo)
                .ToList();

            var disponibleTotal = ordenados.Sum(i => i.CantidadRestante);
            if (disponibleTotal < cantidadRequerida)
            {
                return ServiceResult<List<MovimientoInventario>>.Fail(
                    $"Stock insuficiente para '{tipo.Nombre}': se requieren {cantidadRequerida:0.###} {tipo.UnidadMedida} y solo hay {disponibleTotal:0.###} {tipo.UnidadMedida} disponibles (no vencidos).");
            }

            var restantePorConsumir = cantidadRequerida;
            var ahoraUtc = DateTime.UtcNow;
            var motivoLimpio = string.IsNullOrWhiteSpace(motivo)
                ? $"Consumo automático por turno ({tipo.Nombre})"
                : motivo.Trim();
            var movimientos = new List<MovimientoInventario>();

            foreach (var insumo in ordenados)
            {
                if (restantePorConsumir <= 0m)
                    break;

                var aDescontar = Math.Min(insumo.CantidadRestante, restantePorConsumir);
                if (aDescontar <= 0m)
                    continue;

                insumo.CantidadRestante -= aDescontar;
                insumo.FechaApertura ??= fechaOperacion;
                insumo.Estado = insumo.CantidadRestante == 0m ? EstadosInsumo.Agotado : EstadosInsumo.Abierto;
                restantePorConsumir -= aDescontar;

                var mov = new MovimientoInventario
                {
                    IdInsumo = insumo.IdInsumo,
                    IdUsuario = idUsuario,
                    Fecha = ahoraUtc,
                    TipoMovimiento = TiposMovimientoInventario.Consumo,
                    Cantidad = aDescontar,
                    Motivo = motivoLimpio
                };
                _context.MovimientosInventario.Add(mov);
                movimientos.Add(mov);

                _auditoriaService.AgregarSinGuardar(
                    idUsuario,
                    "MovimientoInventario",
                    "Insumo",
                    ResultadosAuditoria.Exito,
                    $"Consumo en insumo #{insumo.IdInsumo} ({tipo.Nombre}): {aDescontar:0.###} {tipo.UnidadMedida}. Restante: {insumo.CantidadRestante:0.###}. Motivo: {motivoLimpio}");
            }

            if (restantePorConsumir > 0m)
            {
                return ServiceResult<List<MovimientoInventario>>.Fail(
                    $"No se pudo completar el consumo de '{tipo.Nombre}' sin generar existencias negativas.");
            }

            await _context.SaveChangesAsync();
            return ServiceResult<List<MovimientoInventario>>.Ok(movimientos, "Consumo de insumo registrado.");
        }
    }
}

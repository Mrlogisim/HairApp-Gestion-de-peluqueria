using System.Text.RegularExpressions;
using HairApp.Data;
using HairApp.Models;
using HairApp.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    public class ServicioService
    {
        private readonly ApplicationDbContext _context;
        private readonly AuditoriaService? _auditoriaService;

        public ServicioService(ApplicationDbContext context, AuditoriaService? auditoriaService = null)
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

        private static int? NormalizarUsuarioAuditoria(int? idUsuario) =>
            idUsuario is > 0 ? idUsuario : null;

        private static string? NormalizarEstadoRegistro(string? estado)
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

        // MÉTODO NUEVO: Para la paginación de servicios/index.html
        public Task<(List<Servicio> Servicios, int TotalCount, int TotalPages)> ObtenerPaginadosAsync(
            int pagina = 1,
            int cantidadPorPagina = 10,
            string? search = null) =>
            ObtenerPaginadosAsync(pagina, cantidadPorPagina, search, EstadosRegistro.Activo);

        public async Task<(List<Servicio> Servicios, int TotalCount, int TotalPages)> ObtenerPaginadosAsync(
            int pagina,
            int cantidadPorPagina,
            string? search,
            string? estado)
        {
            if (pagina < 1) pagina = 1;
            if (cantidadPorPagina < 1) cantidadPorPagina = 10;

            var query = _context.Servicios.AsNoTracking().AsQueryable();
            var estadoFiltro = string.IsNullOrWhiteSpace(estado) ? EstadosRegistro.Activo : estado.Trim();

            if (!string.Equals(estadoFiltro, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                var estadoLower = estadoFiltro.ToLowerInvariant();
                query = query.Where(s => s.Estado.ToLower() == estadoLower);
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = NormalizarTexto(search).ToLowerInvariant();
                var esId = int.TryParse(search.Trim(), out var idBuscado);
                query = query.Where(s =>
                    (esId && s.Id_servicio == idBuscado) ||
                    s.Nombre.ToLower().Contains(term) ||
                    s.Descripcion.ToLower().Contains(term));
            }

            var totalCount = await query.CountAsync();
            var totalPages = totalCount == 0 ? 1 : (int)Math.Ceiling(totalCount / (double)cantidadPorPagina);
            if (pagina > totalPages) pagina = totalPages;

            var servicios = await query
                .OrderBy(s => s.Nombre)
                .ThenBy(s => s.Id_servicio)
                .Skip((pagina - 1) * cantidadPorPagina)
                .Take(cantidadPorPagina)
                .ToListAsync();

            return (servicios, totalCount, totalPages);
        }

        public async Task<(int TotalActivos, int TotalInactivos)> ObtenerConteosEstadoAsync()
        {
            var activos = await _context.Servicios.AsNoTracking().CountAsync(s => s.Estado == EstadosRegistro.Activo);
            var inactivos = await _context.Servicios.AsNoTracking().CountAsync(s => s.Estado != EstadosRegistro.Activo);
            return (activos, inactivos);
        }

        // Métodos existentes (mantenidos)
        public async Task<List<Servicio>> ObtenerTodosAsync()
        {
            return await _context.Servicios
                .AsNoTracking()
                .Where(s => s.Estado == EstadosRegistro.Activo)
                .OrderBy(s => s.Nombre)
                .ToListAsync();
        }

        public async Task<List<LandingServicioVm>> ObtenerCatalogoPublicoAsync()
        {
            return await _context.Servicios
                .AsNoTracking()
                .Where(s => s.Estado == EstadosRegistro.Activo)
                .OrderBy(s => s.Nombre)
                .ThenBy(s => s.Id_servicio)
                .Select(s => new LandingServicioVm
                {
                    IdServicio = s.Id_servicio,
                    Nombre = s.Nombre,
                    Descripcion = s.Descripcion,
                    Precio = s.Precio,
                    Duracion = s.Duracion
                })
                .ToListAsync();
        }

        public async Task<Servicio?> ObtenerPorIdAsync(int id)
        {
            return await _context.Servicios.FirstOrDefaultAsync(i => i.Id_servicio == id);
        }

        public async Task CrearAsync(Servicio servicio)
        {
            _context.Add(servicio);
            await _context.SaveChangesAsync();
        }

        public async Task ActualizarAsync(Servicio servicio)
        {
            _context.Update(servicio);
            await _context.SaveChangesAsync();
        }

        // Baja lógica: se conserva el historial de turnos y ventas
        public async Task EliminarAsync(int id)
        {
            var servicio = await _context.Servicios.FindAsync(id);
            if (servicio != null)
            {
                servicio.Estado = EstadosRegistro.Inactivo;
                await _context.SaveChangesAsync();
            }
        }

        public async Task<bool> ExisteAsync(int id)
        {
            return await _context.Servicios.AnyAsync(i => i.Id_servicio == id);
        }

        // MÉTODO NUEVO: Para validación de nombre único
        public async Task<bool> ExisteNombreAsync(string nombre, int idExcluir = 0)
        {
            var nombreNorm = NormalizarTexto(nombre).ToLowerInvariant();
            if (string.IsNullOrEmpty(nombreNorm)) return false;

            var existentes = await _context.Servicios
                .AsNoTracking()
                .Where(s => s.Id_servicio != idExcluir)
                .Select(s => s.Nombre)
                .ToListAsync();

            return existentes.Any(n => NormalizarTexto(n).ToLowerInvariant() == nombreNorm);
        }


        // NUEVO 25/11/25: Para registrar servicios con insumos asociados

        // ServicioService.cs
        // AGREGAR RELACIONES (CREAR)
        // Los "insumos" de un servicio son TIPOS de insumo (receta). La interfaz actual aún no captura
        // cantidad_estimada, por lo que se registra 0 hasta que el caso de uso correspondiente la incorpore.
        public async Task AgregarInsumosAsync(int idServicio, List<int> insumosIds)
        {
            foreach (var idTipoInsumo in insumosIds.Distinct())
            {
                _context.ServicioInsumo.Add(new ServicioInsumo
                {
                    Id_Servicio = idServicio,
                    Id_TipoInsumo = idTipoInsumo,
                    Cantidad_Estimada = 0m
                });
            }

            await _context.SaveChangesAsync();
        }

        // ACTUALIZAR RELACIONES (EDITAR)
        public async Task ActualizarInsumosAsync(int idServicio, List<int> insumosIds)
        {
            // 1. Borrar los existentes
            var existentes = _context.ServicioInsumo
                .Where(s => s.Id_Servicio == idServicio);

            _context.ServicioInsumo.RemoveRange(existentes);
            await _context.SaveChangesAsync();

            // 2. Crear los nuevos
            await AgregarInsumosAsync(idServicio, insumosIds);
        }



        // Para obtener los ids insumos por servicio
        public async Task<List<int>> ObtenerIdsInsumosPorServicioAsync(int idServicio)
        {
            try
            {
                Console.WriteLine($"🔍 [SERVICE] Buscando insumos para servicio: {idServicio}");

                // Validación básica
                if (idServicio <= 0)
                {
                    Console.WriteLine("❌ ID de servicio inválido en servicio");
                    return new List<int>();
                }

                // Método 1: Intentar con DbSet normal primero
                try
                {
                    Console.WriteLine("🔄 Intentando con DbSet ServicioInsumo...");
                    var resultado = await _context.ServicioInsumo
                        .Where(x => x.Id_Servicio == idServicio)
                        .Select(x => x.Id_TipoInsumo)
                        .ToListAsync();

                    Console.WriteLine($"✅ DbSet exitoso. Encontrados: {resultado.Count} insumos");
                    return resultado;
                }
                catch (Exception dbSetEx)
                {
                    Console.WriteLine($"❌ DbSet falló: {dbSetEx.Message}");

                    // Método 2: Intentar con Set<T>()
                    try
                    {
                        Console.WriteLine("🔄 Intentando con Set<ServicioInsumo>()...");
                        var resultado = await _context.Set<ServicioInsumo>()
                            .Where(x => x.Id_Servicio == idServicio)
                            .Select(x => x.Id_TipoInsumo)
                            .ToListAsync();

                        Console.WriteLine($"✅ Set<T> exitoso. Encontrados: {resultado.Count} insumos");
                        return resultado;
                    }
                    catch (Exception setEx)
                    {
                        Console.WriteLine($"❌ Set<T> también falló: {setEx.Message}");

                        // Método 3: Consulta SQL raw como último recurso
                        try
                        {
                            Console.WriteLine("🔄 Intentando con SQL raw...");
                            var resultado = await _context.Database
                                .SqlQuery<int>($"SELECT \"id_tipoInsumo\" AS \"Value\" FROM \"ServicioInsumo\" WHERE \"id_servicio\" = {idServicio}")
                                .ToListAsync();

                            Console.WriteLine($"✅ SQL raw exitoso. Encontrados: {resultado.Count} insumos");
                            return resultado;
                        }
                        catch (Exception sqlEx)
                        {
                            Console.WriteLine($"❌ SQL raw también falló: {sqlEx.Message}");
                            throw new Exception($"Todos los métodos fallaron. Último error: {sqlEx.Message}");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"💥 ERROR en ObtenerIdsInsumosPorServicioAsync: {ex.Message}");
                throw; // Relanzar para que el controller lo capture
            }
        }

        // ==================================================================
        // Integración con Equipamientos concretos (ServicioEquipamiento)
        // ==================================================================
        public async Task<List<ServicioEquipamientoDetalleVm>> ObtenerEquipamientosDeServicioAsync(int idServicio)
        {
            if (idServicio <= 0)
                return new List<ServicioEquipamientoDetalleVm>();

            return await _context.ServicioEquipamientos
                .AsNoTracking()
                .Where(se => se.IdServicio == idServicio)
                .OrderBy(se => se.Equipamiento!.Nombre)
                .Select(se => new ServicioEquipamientoDetalleVm
                {
                    IdEquipamiento = se.IdEquipamiento,
                    Nombre = se.Equipamiento!.Nombre,
                    Marca = se.Equipamiento.Marca,
                    NroSerie = se.Equipamiento.NroSerie,
                    Estado = se.Equipamiento.Estado,
                    CantidadRequerida = se.CantidadRequerida
                })
                .ToListAsync();
        }

        public async Task<ServiceResult<List<ServicioEquipamientoInputVm>>> ValidarEquipamientosParaServicioAsync(
            List<ServicioEquipamientoInputVm>? items,
            int? idServicioExistente = null)
        {
            var lista = items ?? new List<ServicioEquipamientoInputVm>();
            if (lista.Any(x => x.IdEquipamiento <= 0))
                return ServiceResult<List<ServicioEquipamientoInputVm>>.Fail("Se incluyó un identificador de equipamiento inválido.");

            if (lista.Any(x => x.CantidadRequerida <= 0))
                return ServiceResult<List<ServicioEquipamientoInputVm>>.Fail("La cantidad requerida de cada equipamiento debe ser un número entero positivo.");

            if (lista.GroupBy(x => x.IdEquipamiento).Any(g => g.Count() > 1))
                return ServiceResult<List<ServicioEquipamientoInputVm>>.Fail("No se puede repetir un mismo equipamiento en el servicio.");

            var yaAsociados = new HashSet<int>();
            if (idServicioExistente.HasValue && idServicioExistente.Value > 0)
            {
                var actualesIds = await _context.ServicioEquipamientos
                    .AsNoTracking()
                    .Where(se => se.IdServicio == idServicioExistente.Value)
                    .Select(se => se.IdEquipamiento)
                    .ToListAsync();
                yaAsociados = actualesIds.ToHashSet();

                var nuevosIds = lista.Select(x => x.IdEquipamiento).ToHashSet();
                var desvinculados = yaAsociados.Where(id => !nuevosIds.Contains(id)).ToList();

                if (desvinculados.Count > 0)
                {
                    var servicioTieneTurnos = await _context.TurnoDetalles
                        .AsNoTracking()
                        .AnyAsync(td => td.Id_Servicio == idServicioExistente.Value && td.Turno != null);

                    if (servicioTieneTurnos)
                    {
                        return ServiceResult<List<ServicioEquipamientoInputVm>>.Fail(
                            "No es posible desvincular equipamientos de este servicio porque posee turnos registrados.");
                    }
                }
            }

            if (lista.Count == 0)
                return ServiceResult<List<ServicioEquipamientoInputVm>>.Ok(new List<ServicioEquipamientoInputVm>(), "OK");

            var idsSolicitados = lista.Select(x => x.IdEquipamiento).ToList();
            var equipamientosDb = await _context.Equipamientos
                .AsNoTracking()
                .Where(e => idsSolicitados.Contains(e.IdEquipamiento))
                .Select(e => new { e.IdEquipamiento, e.Nombre, e.Estado })
                .ToListAsync();

            if (equipamientosDb.Count != idsSolicitados.Count)
                return ServiceResult<List<ServicioEquipamientoInputVm>>.Fail("Uno o más equipamientos seleccionados no existen.");

            foreach (var eq in equipamientosDb)
            {
                if (!yaAsociados.Contains(eq.IdEquipamiento) && eq.Estado != EstadosEquipamiento.Activo)
                {
                    return ServiceResult<List<ServicioEquipamientoInputVm>>.Fail(
                        $"El equipamiento '{eq.Nombre}' no está disponible en estado Activo para nuevas asignaciones.");
                }
            }

            return ServiceResult<List<ServicioEquipamientoInputVm>>.Ok(lista, "OK");
        }

        private async Task SincronizarEquipamientosSinGuardarAsync(
            int idServicio,
            List<ServicioEquipamientoInputVm> itemsValidados)
        {
            var existentes = await _context.ServicioEquipamientos
                .Where(se => se.IdServicio == idServicio)
                .ToListAsync();

            var mapaExistentes = existentes.ToDictionary(se => se.IdEquipamiento);
            var idsNuevos = itemsValidados.Select(x => x.IdEquipamiento).ToHashSet();

            var aEliminar = existentes.Where(se => !idsNuevos.Contains(se.IdEquipamiento)).ToList();
            if (aEliminar.Count > 0)
                _context.ServicioEquipamientos.RemoveRange(aEliminar);

            foreach (var item in itemsValidados)
            {
                if (mapaExistentes.TryGetValue(item.IdEquipamiento, out var rel))
                {
                    rel.CantidadRequerida = item.CantidadRequerida;
                }
                else
                {
                    _context.ServicioEquipamientos.Add(new ServicioEquipamiento
                    {
                        IdServicio = idServicio,
                        IdEquipamiento = item.IdEquipamiento,
                        CantidadRequerida = item.CantidadRequerida
                    });
                }
            }
        }

        private async Task<(ServiceResult? Error, string Nombre, string Descripcion, string Estado)> ValidarServicioBaseAsync(
            Servicio servicio,
            int idExcluir = 0)
        {
            var nombre = NormalizarTexto(servicio.Nombre);
            var descripcion = (servicio.Descripcion ?? string.Empty).Trim();
            var estado = NormalizarEstadoRegistro(servicio.Estado);

            if (string.IsNullOrEmpty(nombre))
                return (ServiceResult.Fail("El nombre del servicio es obligatorio.", nameof(servicio.Nombre)), nombre, descripcion, string.Empty);

            if (nombre.Length > 100)
                return (ServiceResult.Fail("El nombre del servicio no puede superar los 100 caracteres.", nameof(servicio.Nombre)), nombre, descripcion, string.Empty);

            if (string.IsNullOrWhiteSpace(descripcion))
                return (ServiceResult.Fail("La descripción del servicio es obligatoria.", nameof(servicio.Descripcion)), nombre, descripcion, string.Empty);

            if (descripcion.Length > 500)
                return (ServiceResult.Fail("La descripción no puede superar los 500 caracteres.", nameof(servicio.Descripcion)), nombre, descripcion, string.Empty);

            if (servicio.Precio <= 0m)
                return (ServiceResult.Fail("El precio del servicio debe ser estrictamente mayor a 0.", nameof(servicio.Precio)), nombre, descripcion, string.Empty);

            if (servicio.Duracion <= 0)
                return (ServiceResult.Fail("La duración del servicio debe ser mayor a 0 minutos.", nameof(servicio.Duracion)), nombre, descripcion, string.Empty);

            if (estado == null)
                return (ServiceResult.Fail("El estado indicado para el servicio no es válido.", nameof(servicio.Estado)), nombre, descripcion, string.Empty);

            if (await ExisteNombreAsync(nombre, idExcluir))
            {
                var msg = idExcluir > 0
                    ? "Ya existe otro servicio con este nombre."
                    : $"Ya existe un servicio con el nombre '{nombre}'.";
                return (ServiceResult.Fail(msg, nameof(servicio.Nombre)), nombre, descripcion, estado);
            }

            return (null, nombre, descripcion, estado);
        }

        public async Task<ServiceResult<List<int>>> ValidarInsumosParaServicioAsync(
            List<int>? insumosIds,
            int? idServicioExistente = null)
        {
            if (insumosIds == null || insumosIds.Count == 0)
                return ServiceResult<List<int>>.Ok(new List<int>(), "OK");

            if (insumosIds.Any(id => id <= 0))
                return ServiceResult<List<int>>.Fail("Se incluyó un identificador de tipo de insumo inválido.");

            var idsUnicos = insumosIds.Distinct().ToList();
            var yaAsociados = new HashSet<int>();
            if (idServicioExistente.HasValue && idServicioExistente.Value > 0)
            {
                var actuales = await _context.ServicioInsumo
                    .AsNoTracking()
                    .Where(si => si.Id_Servicio == idServicioExistente.Value)
                    .Select(si => si.Id_TipoInsumo)
                    .ToListAsync();
                yaAsociados = actuales.ToHashSet();
            }

            var tiposDb = await _context.TiposInsumo
                .AsNoTracking()
                .Where(t => idsUnicos.Contains(t.IdTipoInsumo))
                .Select(t => new { t.IdTipoInsumo, t.Nombre, t.EstadoTipoInsumo })
                .ToListAsync();

            if (tiposDb.Count != idsUnicos.Count)
                return ServiceResult<List<int>>.Fail("Uno o más tipos de insumo seleccionados no existen.");

            foreach (var tipo in tiposDb)
            {
                if (!yaAsociados.Contains(tipo.IdTipoInsumo) && tipo.EstadoTipoInsumo != EstadosRegistro.Activo)
                {
                    return ServiceResult<List<int>>.Fail(
                        $"El tipo de insumo '{tipo.Nombre}' está inactivo y no puede asociarse a nuevas configuraciones.");
                }
            }

            return ServiceResult<List<int>>.Ok(idsUnicos, "OK");
        }

        public async Task<ServiceResult<List<ServicioInsumoInputVm>>> ValidarInsumosConCantidadParaServicioAsync(
            List<ServicioInsumoInputVm>? items,
            int? idServicioExistente = null)
        {
            var lista = items ?? new List<ServicioInsumoInputVm>();
            if (lista.Count == 0)
                return ServiceResult<List<ServicioInsumoInputVm>>.Ok(new List<ServicioInsumoInputVm>(), "OK");

            if (lista.Any(x => x.IdTipoInsumo <= 0))
                return ServiceResult<List<ServicioInsumoInputVm>>.Fail("Se incluyó un identificador de tipo de insumo inválido.");

            if (lista.Any(x => x.CantidadEstimada <= 0m))
                return ServiceResult<List<ServicioInsumoInputVm>>.Fail("La cantidad estimada de cada insumo asociado al servicio debe ser mayor a 0.");

            if (lista.GroupBy(x => x.IdTipoInsumo).Any(g => g.Count() > 1))
                return ServiceResult<List<ServicioInsumoInputVm>>.Fail("No se puede repetir un mismo tipo de insumo en la receta del servicio.");

            var idsSolicitados = lista.Select(x => x.IdTipoInsumo).ToList();
            var validIds = await ValidarInsumosParaServicioAsync(idsSolicitados, idServicioExistente);
            if (!validIds.Succeeded)
                return ServiceResult<List<ServicioInsumoInputVm>>.Fail(validIds.Message);

            var normalizados = lista
                .Select(x => new ServicioInsumoInputVm
                {
                    IdTipoInsumo = x.IdTipoInsumo,
                    CantidadEstimada = Math.Round(x.CantidadEstimada, 3, MidpointRounding.AwayFromZero)
                })
                .ToList();

            return ServiceResult<List<ServicioInsumoInputVm>>.Ok(normalizados, "OK");
        }

        public async Task<ServiceResult<Servicio>> CrearConAsociacionesAsync(
            Servicio servicio,
            List<int>? insumosIds,
            List<ServicioEquipamientoInputVm>? equipamientos,
            int? idUsuario = null,
            List<ServicioInsumoInputVm>? insumosConCantidad = null)
        {
            var validBase = await ValidarServicioBaseAsync(servicio);
            if (validBase.Error != null)
                return ServiceResult<Servicio>.Fail(validBase.Error.Message);

            List<ServicioInsumoInputVm> insumosFinal;
            if (insumosConCantidad != null)
            {
                var validConCant = await ValidarInsumosConCantidadParaServicioAsync(insumosConCantidad);
                if (!validConCant.Succeeded)
                    return ServiceResult<Servicio>.Fail(validConCant.Message);
                insumosFinal = validConCant.Data!;
            }
            else
            {
                var validIns = await ValidarInsumosParaServicioAsync(insumosIds);
                if (!validIns.Succeeded)
                    return ServiceResult<Servicio>.Fail(validIns.Message);
                insumosFinal = validIns.Data!
                    .Select(id => new ServicioInsumoInputVm { IdTipoInsumo = id, CantidadEstimada = 0m })
                    .ToList();
            }

            var validEq = await ValidarEquipamientosParaServicioAsync(equipamientos);
            if (!validEq.Succeeded)
                return ServiceResult<Servicio>.Fail(validEq.Message);

            servicio.Nombre = validBase.Nombre;
            servicio.Descripcion = validBase.Descripcion;
            servicio.Estado = validBase.Estado;

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                _context.Servicios.Add(servicio);
                await _context.SaveChangesAsync();

                foreach (var itemIns in insumosFinal)
                {
                    _context.ServicioInsumo.Add(new ServicioInsumo
                    {
                        Id_Servicio = servicio.Id_servicio,
                        Id_TipoInsumo = itemIns.IdTipoInsumo,
                        Cantidad_Estimada = itemIns.CantidadEstimada
                    });
                }

                await SincronizarEquipamientosSinGuardarAsync(servicio.Id_servicio, validEq.Data!);

                _auditoriaService?.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Alta",
                    "Servicio",
                    ResultadosAuditoria.Exito,
                    $"Alta de servicio #{servicio.Id_servicio}: '{servicio.Nombre}' (${servicio.Precio:N2}, {servicio.Duracion} min, Insumos: {insumosFinal.Count}, Equipamientos: {validEq.Data!.Count}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Servicio>.Ok(servicio, "Servicio creado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Servicio>.Fail("No se pudo crear el servicio. Verifique los datos e intente nuevamente.");
            }
        }

        public async Task<ServiceResult<Servicio>> ActualizarConAsociacionesAsync(
            Servicio servicio,
            List<int>? insumosIds,
            List<ServicioEquipamientoInputVm>? equipamientos,
            int? idUsuario = null,
            List<ServicioInsumoInputVm>? insumosConCantidad = null)
        {
            var existente = await _context.Servicios
                .FirstOrDefaultAsync(s => s.Id_servicio == servicio.Id_servicio);
            if (existente == null)
                return ServiceResult<Servicio>.Fail("El servicio indicado no existe.");

            var validBase = await ValidarServicioBaseAsync(servicio, servicio.Id_servicio);
            if (validBase.Error != null)
                return ServiceResult<Servicio>.Fail(validBase.Error.Message);

            if (existente.Estado == EstadosRegistro.Activo && validBase.Estado == EstadosRegistro.Inactivo)
            {
                var bloqueo = await ValidarBloqueoDesactivacionAsync(existente.Id_servicio);
                if (bloqueo != null)
                    return ServiceResult<Servicio>.Fail(bloqueo);
            }

            if (servicio.Precio < existente.Precio)
            {
                var hoy = DateOnly.FromDateTime(DateTime.Today);
                var promosFijasActivas = await _context.PromoServicios
                    .AsNoTracking()
                    .Where(ps => ps.IdServicio == existente.Id_servicio &&
                                 ps.Promocion!.Estado == EstadosRegistro.Activo &&
                                 ps.Promocion.FechaFin >= hoy &&
                                 ps.Promocion.TipoDescuento == TiposDescuentoPromocion.MontoFijo)
                    .Select(ps => new
                    {
                        ps.Promocion!.Nombre,
                        ps.Promocion.Valor,
                        BaseActual = ps.Promocion.PromoServicios!.Sum(p2 =>
                            p2.IdServicio == existente.Id_servicio ? servicio.Precio : p2.Servicio!.Precio)
                    })
                    .ToListAsync();

                var promoInvalida = promosFijasActivas.FirstOrDefault(p => p.Valor > p.BaseActual);
                if (promoInvalida != null)
                {
                    return ServiceResult<Servicio>.Fail(
                        $"No es posible reducir el precio del servicio porque la promoción activa '{promoInvalida.Nombre}' posee un descuento fijo (${promoInvalida.Valor:N2}) superior a la base resultante (${promoInvalida.BaseActual:N2}).");
                }
            }

            var usarConCantidad = insumosConCantidad != null;
            List<ServicioInsumoInputVm> insumosFinal;
            if (usarConCantidad)
            {
                var validConCant = await ValidarInsumosConCantidadParaServicioAsync(insumosConCantidad, servicio.Id_servicio);
                if (!validConCant.Succeeded)
                    return ServiceResult<Servicio>.Fail(validConCant.Message);
                insumosFinal = validConCant.Data!;
            }
            else
            {
                var validIns = await ValidarInsumosParaServicioAsync(insumosIds, servicio.Id_servicio);
                if (!validIns.Succeeded)
                    return ServiceResult<Servicio>.Fail(validIns.Message);
                insumosFinal = validIns.Data!
                    .Select(id => new ServicioInsumoInputVm { IdTipoInsumo = id, CantidadEstimada = 0m })
                    .ToList();
            }

            var validEq = await ValidarEquipamientosParaServicioAsync(equipamientos, servicio.Id_servicio);
            if (!validEq.Succeeded)
                return ServiceResult<Servicio>.Fail(validEq.Message);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                existente.Nombre = validBase.Nombre;
                existente.Precio = servicio.Precio;
                existente.Descripcion = validBase.Descripcion;
                existente.Duracion = servicio.Duracion;
                if (!string.IsNullOrWhiteSpace(servicio.Estado))
                    existente.Estado = validBase.Estado;

                var insumosExistentes = await _context.ServicioInsumo
                    .Where(s => s.Id_Servicio == existente.Id_servicio)
                    .ToListAsync();
                var insumosNuevosIds = insumosFinal.Select(x => x.IdTipoInsumo).ToHashSet();

                var insumosAEliminar = insumosExistentes
                    .Where(s => !insumosNuevosIds.Contains(s.Id_TipoInsumo))
                    .ToList();
                if (insumosAEliminar.Count > 0)
                    _context.ServicioInsumo.RemoveRange(insumosAEliminar);

                var mapaExistentes = insumosExistentes.ToDictionary(s => s.Id_TipoInsumo);
                foreach (var itemIns in insumosFinal)
                {
                    if (mapaExistentes.TryGetValue(itemIns.IdTipoInsumo, out var existenteRel))
                    {
                        if (usarConCantidad)
                            existenteRel.Cantidad_Estimada = itemIns.CantidadEstimada;
                    }
                    else
                    {
                        _context.ServicioInsumo.Add(new ServicioInsumo
                        {
                            Id_Servicio = existente.Id_servicio,
                            Id_TipoInsumo = itemIns.IdTipoInsumo,
                            Cantidad_Estimada = itemIns.CantidadEstimada
                        });
                    }
                }

                await SincronizarEquipamientosSinGuardarAsync(existente.Id_servicio, validEq.Data!);

                _auditoriaService?.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Modificacion",
                    "Servicio",
                    ResultadosAuditoria.Exito,
                    $"Modificación de servicio #{existente.Id_servicio}: '{existente.Nombre}' (${existente.Precio:N2}, {existente.Duracion} min, Estado: {existente.Estado}).");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();

                return ServiceResult<Servicio>.Ok(existente, "Servicio actualizado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult<Servicio>.Fail("No se pudo actualizar el servicio. Verifique los datos e intente nuevamente.");
            }
        }

        private async Task<string?> ValidarBloqueoDesactivacionAsync(int idServicio)
        {
            var tieneTurnosActivos = await _context.TurnoDetalles
                .AsNoTracking()
                .AnyAsync(td =>
                    td.Id_Servicio == idServicio &&
                    td.Turno != null &&
                    (td.Turno.Estado == EstadosTurno.Reservado ||
                     td.Turno.Estado == EstadosTurno.Confirmado ||
                     td.Turno.Estado == EstadosTurno.EnProceso));

            if (tieneTurnosActivos)
                return "No es posible desactivar el servicio porque está asociado a turnos activos (Reservado o Confirmado).";

            var hoy = DateOnly.FromDateTime(DateTime.Today);
            var tienePromosActivas = await _context.PromoServicios
                .AsNoTracking()
                .AnyAsync(ps =>
                    ps.IdServicio == idServicio &&
                    ps.Promocion != null &&
                    ps.Promocion.Estado == EstadosRegistro.Activo &&
                    ps.Promocion.FechaFin >= hoy);

            if (tienePromosActivas)
                return "No es posible desactivar el servicio porque forma parte de una promoción activa vigente.";

            return null;
        }

        public async Task<ServiceResult> DesactivarAsync(int id, int? idUsuario = null)
        {
            if (id <= 0)
                return ServiceResult.Fail("Identificador de servicio inválido.");

            var servicio = await _context.Servicios.FirstOrDefaultAsync(s => s.Id_servicio == id);
            if (servicio == null)
                return ServiceResult.Fail("El servicio indicado no existe.");

            var bloqueo = await ValidarBloqueoDesactivacionAsync(id);
            if (bloqueo != null)
                return ServiceResult.Fail(bloqueo);

            if (servicio.Estado == EstadosRegistro.Inactivo)
                return ServiceResult.Ok("El servicio ya se encuentra inactivo.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                servicio.Estado = EstadosRegistro.Inactivo;

                _auditoriaService?.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Baja",
                    "Servicio",
                    ResultadosAuditoria.Exito,
                    $"Baja lógica de servicio #{servicio.Id_servicio}: '{servicio.Nombre}'.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("Servicio dado de baja correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo dar de baja el servicio.");
            }
        }

        public async Task<ServiceResult> ReactivarAsync(int id, int? idUsuario = null)
        {
            if (id <= 0)
                return ServiceResult.Fail("Identificador de servicio inválido.");

            var servicio = await _context.Servicios.FirstOrDefaultAsync(s => s.Id_servicio == id);
            if (servicio == null)
                return ServiceResult.Fail("El servicio indicado no existe.");

            if (servicio.Precio <= 0m || servicio.Duracion <= 0)
                return ServiceResult.Fail("No se puede reactivar un servicio con precio o duración menor o igual a 0.");

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                servicio.Estado = EstadosRegistro.Activo;

                _auditoriaService?.AgregarSinGuardar(
                    NormalizarUsuarioAuditoria(idUsuario),
                    "Reactivacion",
                    "Servicio",
                    ResultadosAuditoria.Exito,
                    $"Reactivación de servicio #{servicio.Id_servicio}: '{servicio.Nombre}'.");

                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("Servicio reactivado correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudo reactivar el servicio.");
            }
        }

        public async Task<List<ServicioInsumoResumenVm>> ObtenerInsumosDetalleDeServicioAsync(int idServicio)
        {
            if (idServicio <= 0)
                return new List<ServicioInsumoResumenVm>();

            return await _context.ServicioInsumo
                .AsNoTracking()
                .Where(si => si.Id_Servicio == idServicio)
                .OrderBy(si => si.TipoInsumo!.Nombre)
                .Select(si => new ServicioInsumoResumenVm
                {
                    IdTipoInsumo = si.Id_TipoInsumo,
                    Nombre = si.TipoInsumo!.Nombre,
                    Marca = si.TipoInsumo.Marca,
                    UnidadMedida = si.TipoInsumo.UnidadMedida,
                    CantidadEstimada = si.Cantidad_Estimada
                })
                .ToListAsync();
        }

        public async Task<List<ServicioPromocionResumenVm>> ObtenerPromocionesDeServicioAsync(int idServicio)
        {
            if (idServicio <= 0)
                return new List<ServicioPromocionResumenVm>();

            return await _context.PromoServicios
                .AsNoTracking()
                .Where(ps => ps.IdServicio == idServicio)
                .OrderBy(ps => ps.Promocion!.Nombre)
                .Select(ps => new ServicioPromocionResumenVm
                {
                    IdPromocion = ps.IdPromocion,
                    Nombre = ps.Promocion!.Nombre,
                    TipoDescuento = ps.Promocion.TipoDescuento,
                    Valor = ps.Promocion.Valor,
                    FechaInicio = ps.Promocion.FechaInicio,
                    FechaFin = ps.Promocion.FechaFin,
                    Estado = ps.Promocion.Estado,
                    CantidadServiciosCombo = ps.Promocion.PromoServicios!.Count()
                })
                .ToListAsync();
        }

        public async Task<ServiceResult> ActualizarEquipamientosAsync(
            int idServicio,
            List<ServicioEquipamientoInputVm>? equipamientos)
        {
            var existe = await _context.Servicios.AsNoTracking().AnyAsync(s => s.Id_servicio == idServicio);
            if (!existe)
                return ServiceResult.Fail("El servicio indicado no existe.");

            var validEq = await ValidarEquipamientosParaServicioAsync(equipamientos, idServicio);
            if (!validEq.Succeeded)
                return ServiceResult.Fail(validEq.Message);

            await using var tx = await _context.Database.BeginTransactionAsync();
            try
            {
                await SincronizarEquipamientosSinGuardarAsync(idServicio, validEq.Data!);
                await _context.SaveChangesAsync();
                await tx.CommitAsync();
                return ServiceResult.Ok("Equipamientos del servicio actualizados correctamente.");
            }
            catch (Exception)
            {
                await tx.RollbackAsync();
                _context.ChangeTracker.Clear();
                return ServiceResult.Fail("No se pudieron actualizar los equipamientos del servicio.");
            }
        }
    }
}
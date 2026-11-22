using HairApp.Data;
using HairApp.Models;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    public class ServicioService
    {
        private readonly ApplicationDbContext _context;

        public ServicioService(ApplicationDbContext context)
        {
            _context = context;
        }

        // MÉTODO NUEVO: Para la paginación de servicios/index.html
        public async Task<(List<Servicio> Servicios, int TotalCount, int TotalPages)> ObtenerPaginadosAsync(
            int pagina = 1,
            int cantidadPorPagina = 10,
            string? search = null)
        {
            // Validar parámetros
            if (pagina < 1) pagina = 1;
            if (cantidadPorPagina < 1) cantidadPorPagina = 10;

            // Construir query base (solo servicios activos: la baja es lógica)
            var query = _context.Servicios.Where(s => s.Estado == EstadosRegistro.Activo);

            // Aplicar búsqueda si existe
            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(s =>
                    s.Nombre.Contains(search) ||
                    (s.Descripcion != null && s.Descripcion.Contains(search))
                );
            }

            // Obtener conteo total (para calcular páginas)
            var totalCount = await query.CountAsync();

            // Calcular total de páginas
            var totalPages = (int)Math.Ceiling(totalCount / (double)cantidadPorPagina);

            // Aplicar paginación (EFICIENTE - se ejecuta en SQL)
            var servicios = await query
                .OrderBy(s => s.Nombre)
                .Skip((pagina - 1) * cantidadPorPagina)
                .Take(cantidadPorPagina)
                .ToListAsync();

            return (servicios, totalCount, totalPages);
        }

        // Métodos existentes (mantenidos)
        public async Task<List<Servicio>> ObtenerTodosAsync()
        {
            return await _context.Servicios.Where(s => s.Estado == EstadosRegistro.Activo).ToListAsync();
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
            return await _context.Servicios
                .AnyAsync(s =>
                    s.Nombre.ToLower() == nombre.ToLower() &&
                    s.Id_servicio != idExcluir);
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


    }
}
using HairApp.Data;
using HairApp.Models;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    public class PeluqueroService
    {
        private readonly ApplicationDbContext _context;
        private readonly RolService _rolService;

        public PeluqueroService(ApplicationDbContext context, RolService rolService)
        {
            _context = context;
            _rolService = rolService;
        }

        // Los datos personales (nombre, apellido, teléfono, email, estado) viven en Usuario
        private IQueryable<Peluquero> ConUsuario() => _context.Peluqueros.Include(p => p.Usuario);

        // MÉTODO: Para paginación de peluqueros
        public async Task<(List<Peluquero> Peluqueros, int TotalCount, int TotalPages)> ObtenerPaginadosAsync(
            int pagina = 1,
            int cantidadPorPagina = 10,
            string? search = null,
            bool? activo = null)
        {
            // Validar parámetros
            if (pagina < 1) pagina = 1;
            if (cantidadPorPagina < 1) cantidadPorPagina = 10;

            // Construir query base
            var query = ConUsuario();

            // Aplicar búsqueda si existe
            if (!string.IsNullOrEmpty(search))
            {
                query = query.Where(p =>
                    p.Usuario!.Nombre.Contains(search) ||
                    p.Usuario.Apellido.Contains(search) ||
                    (p.Usuario.Telefono != null && p.Usuario.Telefono.Contains(search)) ||
                    (p.Usuario.Email != null && p.Usuario.Email.Contains(search)) ||
                    (p.Especialidad != null && p.Especialidad.Contains(search))
                );
            }

            // Filtrar por estado activo/inactivo
            if (activo.HasValue)
            {
                query = activo.Value
                    ? query.Where(p => p.Usuario!.Estado == EstadosRegistro.Activo)
                    : query.Where(p => p.Usuario!.Estado != EstadosRegistro.Activo);
            }

            // Obtener conteo total (para calcular páginas)
            var totalCount = await query.CountAsync();

            // Calcular total de páginas
            var totalPages = (int)Math.Ceiling(totalCount / (double)cantidadPorPagina);

            // Aplicar paginación
            var peluqueros = await query
                .OrderBy(p => p.Usuario!.Apellido)
                .ThenBy(p => p.Usuario!.Nombre)
                .Skip((pagina - 1) * cantidadPorPagina)
                .Take(cantidadPorPagina)
                .ToListAsync();

            return (peluqueros, totalCount, totalPages);
        }

        // Método para obtener todos los peluqueros (sin paginación)
        public async Task<List<Peluquero>> ObtenerTodosAsync(bool? activo = null)
        {
            var query = ConUsuario();

            if (activo.HasValue)
            {
                query = activo.Value
                    ? query.Where(p => p.Usuario!.Estado == EstadosRegistro.Activo)
                    : query.Where(p => p.Usuario!.Estado != EstadosRegistro.Activo);
            }

            return await query
                .OrderBy(p => p.Usuario!.Apellido)
                .ThenBy(p => p.Usuario!.Nombre)
                .ToListAsync();
        }

        // Obtener peluquero por ID
        public async Task<Peluquero?> ObtenerPorIdAsync(int id)
        {
            return await ConUsuario().FirstOrDefaultAsync(p => p.Id == id);
        }

        // Crear nuevo peluquero (se crea también su Usuario)
        public async Task CrearAsync(Peluquero peluquero)
        {
            var usuario = peluquero.Usuario ??= new Usuario();
            var rol = await _rolService.ObtenerOCrearAsync(NombresRol.Peluquero, "Peluqueros del salón");

            usuario.IdRol = rol.Id;
            usuario.SecurityStamp = Guid.NewGuid().ToString();
            usuario.ConcurrencyStamp = Guid.NewGuid().ToString();
            usuario.NormalizedEmail = usuario.Email?.ToUpperInvariant();

            _context.Add(peluquero);
            await _context.SaveChangesAsync();
        }

        // Actualizar peluquero existente: se aplican los datos recibidos sobre el Usuario persistido
        public async Task ActualizarAsync(Peluquero peluquero)
        {
            var existente = await ConUsuario().FirstOrDefaultAsync(p => p.Id == peluquero.Id);
            if (existente?.Usuario == null)
                throw new DbUpdateConcurrencyException("El peluquero no existe.");

            existente.Usuario.Nombre = peluquero.Nombre;
            existente.Usuario.Apellido = peluquero.Apellido;
            existente.Usuario.Telefono = peluquero.Telefono;
            existente.Usuario.Email = peluquero.Email;
            existente.Usuario.NormalizedEmail = peluquero.Email?.ToUpperInvariant();
            existente.Usuario.Estado = peluquero.Activo ? EstadosRegistro.Activo : EstadosRegistro.Inactivo;
            existente.Especialidad = peluquero.Especialidad;

            await _context.SaveChangesAsync();
        }

        // Baja lógica (conserva agenda, turnos e historial)
        public async Task EliminarAsync(int id)
        {
            await CambiarEstadoAsync(id, false);
        }

        // Cambiar estado activo/inactivo
        public async Task CambiarEstadoAsync(int id, bool activo)
        {
            var peluquero = await ConUsuario().FirstOrDefaultAsync(p => p.Id == id);
            if (peluquero?.Usuario != null)
            {
                peluquero.Usuario.Estado = activo ? EstadosRegistro.Activo : EstadosRegistro.Inactivo;
                await _context.SaveChangesAsync();
            }
        }

        // Validar si existe un peluquero
        public async Task<bool> ExisteAsync(int id)
        {
            return await _context.Peluqueros.AnyAsync(p => p.Id == id);
        }

        // Validar si existe un email (para unicidad)
        public async Task<bool> ExisteEmailAsync(string email, int idExcluir = 0)
        {
            if (string.IsNullOrEmpty(email)) return false;

            return await _context.Peluqueros
                .AnyAsync(p =>
                    p.Usuario!.Email != null &&
                    p.Usuario.Email.ToLower() == email.ToLower() &&
                    p.Id != idExcluir);
        }

        // Validar si existe un teléfono (para unicidad)
        public async Task<bool> ExisteTelefonoAsync(string telefono, int idExcluir = 0)
        {
            return await _context.Peluqueros
                .AnyAsync(p =>
                    p.Usuario!.Telefono == telefono &&
                    p.Id != idExcluir);
        }

        // Obtener peluqueros activos para dropdowns
        public async Task<List<Peluquero>> ObtenerActivosAsync()
        {
            return await ObtenerTodosAsync(true);
        }
    }
}

using HairApp.Data;
using HairApp.Models;
using Microsoft.EntityFrameworkCore;

namespace HairApp.Services
{
    public class ClienteService
    {
        private readonly ApplicationDbContext _context;
        private readonly RolService _rolService;

        public ClienteService(ApplicationDbContext context, RolService rolService)
        {
            _context = context;
            _rolService = rolService;
        }

        // Obtener todos los clientes activos (los datos personales viven en Usuario)
        public async Task<List<Cliente>> ObtenerTodosAsync()
        {
            return await _context.Clientes
                .Include(c => c.Usuario)
                .Where(c => c.Usuario!.Estado == EstadosRegistro.Activo)
                .ToListAsync();
        }

        // Obtener un cliente por ID
        public async Task<Cliente?> ObtenerPorIdAsync(int id)
        {
            return await _context.Clientes
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.Id == id);
        }

        // Crear un nuevo cliente: se crea también su Usuario mínimo (sin credenciales, no puede iniciar sesión)
        public async Task CrearAsync(Cliente cliente)
        {
            var usuario = cliente.Usuario ??= new Usuario();
            var rol = await _rolService.ObtenerOCrearAsync(NombresRol.Cliente, "Clientes del salón");

            usuario.IdRol = rol.Id;
            usuario.Estado = EstadosRegistro.Activo;
            usuario.SecurityStamp = Guid.NewGuid().ToString();
            usuario.ConcurrencyStamp = Guid.NewGuid().ToString();
            usuario.NormalizedEmail = usuario.Email?.ToUpperInvariant();

            _context.Clientes.Add(cliente);
            await _context.SaveChangesAsync();
        }

        // Actualizar cliente existente: se aplican los datos recibidos sobre el Usuario persistido
        public async Task ActualizarAsync(Cliente cliente)
        {
            var existente = await _context.Clientes
                .Include(c => c.Usuario)
                .FirstOrDefaultAsync(c => c.Id == cliente.Id);
            if (existente?.Usuario == null)
                throw new DbUpdateConcurrencyException("El cliente no existe.");

            existente.Usuario.Nombre = cliente.Nombre;
            existente.Usuario.Apellido = cliente.Apellido;
            existente.Usuario.Telefono = cliente.Telefono;
            existente.Usuario.Email = cliente.Email;
            existente.Usuario.NormalizedEmail = cliente.Email?.ToUpperInvariant();

            await _context.SaveChangesAsync();
        }

        // Baja lógica: el cliente conserva su historial (turnos, promociones)
        public async Task EliminarAsync(int id)
        {
            var cliente = await _context.Clientes.Include(c => c.Usuario).FirstOrDefaultAsync(c => c.Id == id);
            if (cliente?.Usuario != null)
            {
                cliente.Usuario.Estado = EstadosRegistro.Inactivo;
                await _context.SaveChangesAsync();
            }
        }

        // Verificar existencia de cliente
        public async Task<bool> ExisteAsync(int id)
        {
            return await _context.Clientes.AnyAsync(e => e.Id == id);
        }
    }
}

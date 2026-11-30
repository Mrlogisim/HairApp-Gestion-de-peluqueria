using System.Text.RegularExpressions;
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

        private static string NormalizarTexto(string? texto) =>
            string.IsNullOrWhiteSpace(texto) ? string.Empty : Regex.Replace(texto.Trim(), @"\s+", " ");

        private static string? TrimOrNull(string? texto) =>
            string.IsNullOrWhiteSpace(texto) ? null : NormalizarTexto(texto);

        public static string NormalizarDni(string? dni) =>
            string.IsNullOrWhiteSpace(dni) ? string.Empty : Regex.Replace(dni.Trim(), @"[\s\.\-]", "");

        public static string SoloDigitos(string? telefono) =>
            string.IsNullOrWhiteSpace(telefono) ? string.Empty : Regex.Replace(telefono, @"\D", "");

        // Obtener todos los clientes activos (los datos personales viven en Usuario)
        public async Task<List<Cliente>> ObtenerTodosAsync()
        {
            return await _context.Clientes
                .Include(c => c.Usuario)
                .Where(c => c.Usuario!.Estado == EstadosRegistro.Activo)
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
        /// Nunca identifica automáticamente por coincidencia de nombre y apellido únicamente.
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
                var existente = await _context.Clientes
                    .Include(c => c.Usuario)
                    .FirstOrDefaultAsync(c => c.Id == idClienteExistente.Value);

                if (existente?.Usuario == null)
                    return ServiceResult<Cliente>.Fail("El cliente seleccionado no existe.");

                if (existente.Usuario.Estado != EstadosRegistro.Activo)
                    return ServiceResult<Cliente>.Fail("El cliente seleccionado se encuentra inactivo.");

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

                var activosConDni = await _context.Clientes
                    .Include(c => c.Usuario)
                    .Where(c => c.Usuario != null &&
                                c.Usuario.Estado == EstadosRegistro.Activo &&
                                c.Usuario.Dni != null &&
                                c.Usuario.Dni != "")
                    .ToListAsync();

                var matchesDni = activosConDni
                    .Where(c => string.Equals(NormalizarDni(c.Usuario!.Dni), dniNorm, StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (matchesDni.Count == 1)
                {
                    var cli = matchesDni[0];
                    if (string.IsNullOrWhiteSpace(cli.Usuario!.Telefono) && !string.IsNullOrWhiteSpace(telefonoNorm))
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
                    var activosConTel = await _context.Clientes
                        .Include(c => c.Usuario)
                        .Where(c => c.Usuario != null &&
                                    c.Usuario.Estado == EstadosRegistro.Activo &&
                                    c.Usuario.Telefono != null &&
                                    c.Usuario.Telefono != "")
                        .ToListAsync();

                    var matchesTel = activosConTel
                        .Where(c => SoloDigitos(c.Usuario!.Telefono) == telDigitos)
                        .ToList();

                    if (matchesTel.Count == 1)
                    {
                        var cli = matchesTel[0];
                        if (string.IsNullOrWhiteSpace(cli.Usuario!.Dni) && !string.IsNullOrEmpty(dniNorm))
                            cli.Usuario.Dni = dniNorm;
                        return ServiceResult<Cliente>.Ok(cli, "Cliente existente identificado por teléfono.");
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

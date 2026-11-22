using HairApp.Models;
using Microsoft.AspNetCore.Identity;

namespace HairApp.Services
{
    public static class NombresRol
    {
        public const string Administrador = "Administrador";
        public const string Recepcionista = "Recepcionista";
        public const string Cliente = "Cliente";
        public const string Peluquero = "Peluquero";
    }

    /// <summary>
    /// Resuelve (o crea si no existe) un rol de Identity por nombre. Se usa para asignar Usuario.id_rol
    /// al registrar cuentas o clientes/peluqueros, ya que Usuario.id_rol es obligatorio.
    /// </summary>
    public class RolService
    {
        private readonly RoleManager<Rol> _roleManager;

        public RolService(RoleManager<Rol> roleManager)
        {
            _roleManager = roleManager;
        }

        public async Task<Rol> ObtenerOCrearAsync(string nombre, string? descripcion = null)
        {
            var rol = await _roleManager.FindByNameAsync(nombre);
            if (rol != null) return rol;

            rol = new Rol { Name = nombre, Descripcion = descripcion };
            var resultado = await _roleManager.CreateAsync(rol);
            if (!resultado.Succeeded)
            {
                throw new InvalidOperationException(
                    $"No se pudo crear el rol '{nombre}': " + string.Join("; ", resultado.Errors.Select(e => e.Description)));
            }
            return rol;
        }
    }
}

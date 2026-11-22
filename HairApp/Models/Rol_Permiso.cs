namespace HairApp.Models
{
    /// <summary>Entidad asociativa "Rol_Permisos" (PK compuesta id_rol + id_permiso).</summary>
    public class Rol_Permiso
    {
        public int Id_Rol { get; set; }
        public Rol? Rol { get; set; }

        public int Id_Permiso { get; set; }
        public Permisos? Permiso { get; set; }
    }
}

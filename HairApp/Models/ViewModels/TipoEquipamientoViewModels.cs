using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class TipoEquipamientoFiltroDto
    {
        public string? Search { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public int Pagina { get; set; } = 1;
        public int CantidadPorPagina { get; set; } = 10;
    }

    public class TipoEquipamientoItemVm
    {
        public int IdTipoEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public string EstadoTipoEquipo { get; set; } = EstadosRegistro.Activo;
        public int CantidadEquipamientos { get; set; }
    }

    public class TipoEquipamientoListadoVm
    {
        public List<TipoEquipamientoItemVm> Items { get; set; } = new();
        public TipoEquipamientoFiltroDto Filtro { get; set; } = new();
        public int TotalCount { get; set; }
        public int TotalPages { get; set; }
        public int TotalActivos { get; set; }
        public int TotalInactivos { get; set; }
    }

    public class TipoEquipamientoCrearDto
    {
        [Required(ErrorMessage = "El nombre de la categoría es obligatorio.")]
        [StringLength(120, ErrorMessage = "El nombre no puede superar los 120 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(500, ErrorMessage = "La descripción no puede superar los 500 caracteres.")]
        public string? Descripcion { get; set; }

        [StringLength(30, ErrorMessage = "El estado no puede superar los 30 caracteres.")]
        public string EstadoTipoEquipo { get; set; } = EstadosRegistro.Activo;
    }

    public class TipoEquipamientoEditarDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de categoría inválido.")]
        public int IdTipoEquipamiento { get; set; }

        [Required(ErrorMessage = "El nombre de la categoría es obligatorio.")]
        [StringLength(120, ErrorMessage = "El nombre no puede superar los 120 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(500, ErrorMessage = "La descripción no puede superar los 500 caracteres.")]
        public string? Descripcion { get; set; }

        [Required(ErrorMessage = "El estado es obligatorio.")]
        [StringLength(30, ErrorMessage = "El estado no puede superar los 30 caracteres.")]
        public string EstadoTipoEquipo { get; set; } = EstadosRegistro.Activo;
    }

    public class EquipamientoResumenSimpleVm
    {
        public int IdEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string? NroSerie { get; set; }
        public int Cantidad { get; set; }
        public string Estado { get; set; } = string.Empty;
    }

    public class TipoEquipamientoDetalleVm
    {
        public int IdTipoEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public string EstadoTipoEquipo { get; set; } = string.Empty;
        public List<EquipamientoResumenSimpleVm> Equipamientos { get; set; } = new();
    }
}

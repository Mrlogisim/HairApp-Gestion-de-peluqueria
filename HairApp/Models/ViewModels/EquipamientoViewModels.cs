using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class EquipamientoFiltroDto
    {
        public string? Search { get; set; }
        public string? Marca { get; set; }
        public int? IdTipoEquipamiento { get; set; }
        public bool SoloSinCategoria { get; set; }
        public string Estado { get; set; } = EstadosEquipamiento.Activo;
        public int Pagina { get; set; } = 1;
        public int CantidadPorPagina { get; set; } = 10;
    }

    public class CategoriaResumenVm
    {
        public int IdTipoEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string EstadoTipoEquipo { get; set; } = string.Empty;
    }

    public class EquipamientoItemVm
    {
        public int IdEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string? NroSerie { get; set; }
        public int Cantidad { get; set; }
        public string Estado { get; set; } = string.Empty;
        public List<CategoriaResumenVm> Categorias { get; set; } = new();
        public int CantidadServiciosAsociados { get; set; }
        public bool TieneTurnosAsociados { get; set; }
    }

    public class EquipamientoListadoVm
    {
        public List<EquipamientoItemVm> Items { get; set; } = new();
        public EquipamientoFiltroDto Filtro { get; set; } = new();
        public int TotalCount { get; set; }
        public int TotalPages { get; set; }
        public int TotalActivos { get; set; }
        public int TotalEnMantenimiento { get; set; }
        public int TotalInactivos { get; set; }
        public List<string> MarcasDisponibles { get; set; } = new();
        public List<CategoriaResumenVm> CategoriasDisponibles { get; set; } = new();
    }

    public class EquipamientoCrearDto
    {
        [Required(ErrorMessage = "El nombre del equipamiento es obligatorio.")]
        [StringLength(150, ErrorMessage = "El nombre no puede superar los 150 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(100, ErrorMessage = "La marca no puede superar los 100 caracteres.")]
        public string? Marca { get; set; }

        [StringLength(100, ErrorMessage = "El número de serie no puede superar los 100 caracteres.")]
        public string? NroSerie { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "La cantidad debe ser un número entero mayor a 0.")]
        public int Cantidad { get; set; } = 1;

        [StringLength(30, ErrorMessage = "El estado no puede superar los 30 caracteres.")]
        public string Estado { get; set; } = EstadosEquipamiento.Activo;

        public List<int> TiposEquipamientoIds { get; set; } = new();
    }

    public class EquipamientoEditarDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de equipamiento inválido.")]
        public int IdEquipamiento { get; set; }

        [Required(ErrorMessage = "El nombre del equipamiento es obligatorio.")]
        [StringLength(150, ErrorMessage = "El nombre no puede superar los 150 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(100, ErrorMessage = "La marca no puede superar los 100 caracteres.")]
        public string? Marca { get; set; }

        [StringLength(100, ErrorMessage = "El número de serie no puede superar los 100 caracteres.")]
        public string? NroSerie { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "La cantidad debe ser un número entero mayor a 0.")]
        public int Cantidad { get; set; } = 1;

        [Required(ErrorMessage = "El estado es obligatorio.")]
        [StringLength(30, ErrorMessage = "El estado no puede superar los 30 caracteres.")]
        public string Estado { get; set; } = EstadosEquipamiento.Activo;

        public List<int> TiposEquipamientoIds { get; set; } = new();
    }

    public class ServicioAsociadoEquipamientoVm
    {
        public int IdServicio { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public int CantidadRequerida { get; set; }
        public bool TieneTurnos { get; set; }
    }

    public class EquipamientoDetalleVm
    {
        public int IdEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string? NroSerie { get; set; }
        public int Cantidad { get; set; }
        public string Estado { get; set; } = string.Empty;
        public List<CategoriaResumenVm> Categorias { get; set; } = new();
        public List<ServicioAsociadoEquipamientoVm> Servicios { get; set; } = new();
        public bool TieneTurnosAsociados { get; set; }
    }

    public class EquipamientoResumenEliminacionVm
    {
        public int IdEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public int CantidadCategorias { get; set; }
        public int CantidadServicios { get; set; }
        public List<string> NombresServicios { get; set; } = new();
        public bool TieneTurnosAsociados { get; set; }
        public bool PuedeEliminarODesactivar { get; set; }
        public string MensajeAdvertencia { get; set; } = string.Empty;
    }

    public class ServicioEquipamientoInputVm
    {
        public int IdEquipamiento { get; set; }
        public int CantidadRequerida { get; set; } = 1;
    }

    public class ServicioEquipamientoDetalleVm
    {
        public int IdEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string? NroSerie { get; set; }
        public string Estado { get; set; } = string.Empty;
        public int CantidadRequerida { get; set; }
    }
}

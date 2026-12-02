using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class TipoInsumoFiltroDto
    {
        public string? Search { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public string? Marca { get; set; }
        public string? UnidadMedida { get; set; }
        public int Pagina { get; set; } = 1;
        public int CantidadPorPagina { get; set; } = 10;
    }

    public class TipoInsumoListadoVm
    {
        public List<TipoInsumo> Items { get; set; } = new();
        public TipoInsumoFiltroDto Filtro { get; set; } = new();
        public int TotalCount { get; set; }
        public int TotalPages { get; set; }
        public int TotalActivos { get; set; }
        public int TotalInactivos { get; set; }
        public List<string> MarcasDisponibles { get; set; } = new();
        public List<string> UnidadesDisponibles { get; set; } = new();
    }

    public class TipoInsumoDetalleVm
    {
        public TipoInsumo TipoInsumo { get; set; } = null!;
        public int EnvasesDisponibles { get; set; }
        public int EnvasesCerrados { get; set; }
        public int EnvasesAbiertos { get; set; }
        public decimal CantidadTotalRestante { get; set; }
        public bool BajoStock { get; set; }
        public List<LoteResumenVm> Lotes { get; set; } = new();
    }

    public class RegistrarCompraDto
    {
        [Required(ErrorMessage = "La fecha de compra es obligatoria.")]
        public DateOnly FechaCompra { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [StringLength(150)]
        public string? Proveedor { get; set; }

        [StringLength(120)]
        public string? Comprobante { get; set; }

        [Range(typeof(decimal), "0.01", "999999999999", ErrorMessage = "El total debe ser mayor a 0.")]
        public decimal Total { get; set; }
    }

    public class RegistrarLoteDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar un tipo de insumo.")]
        public int IdTipoInsumo { get; set; }

        public bool UsarCompraExistente { get; set; }

        public int? IdCompraExistente { get; set; }

        public DateOnly FechaCompra { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [StringLength(150)]
        public string? Proveedor { get; set; }

        [StringLength(120)]
        public string? Comprobante { get; set; }

        public decimal? TotalCompra { get; set; }

        [StringLength(80)]
        public string? NroLote { get; set; }

        [Required(ErrorMessage = "La fecha de ingreso es obligatoria.")]
        public DateOnly FechaIngreso { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        public DateOnly? FechaVencimiento { get; set; }

        [Range(1, 10000, ErrorMessage = "La cantidad de envases debe ser mayor a 0.")]
        public int CantidadEnvases { get; set; } = 1;

        [Range(typeof(decimal), "0.01", "999999999999", ErrorMessage = "El costo unitario debe ser mayor a 0.")]
        public decimal CostoUnitario { get; set; }
    }

    public class ModificarLoteDto
    {
        public int IdLote { get; set; }

        [StringLength(80)]
        public string? NroLote { get; set; }

        public DateOnly? FechaVencimiento { get; set; }

        [Range(typeof(decimal), "0.01", "999999999999", ErrorMessage = "El costo unitario debe ser mayor a 0.")]
        public decimal CostoUnitario { get; set; }
    }

    public class LoteResumenVm
    {
        public int IdLote { get; set; }
        public string? NroLote { get; set; }
        public int IdTipoInsumo { get; set; }
        public string TipoInsumoNombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string UnidadMedida { get; set; } = string.Empty;
        public int IdCompra { get; set; }
        public string? Proveedor { get; set; }
        public string? Comprobante { get; set; }
        public DateOnly FechaCompra { get; set; }
        public DateOnly FechaIngreso { get; set; }
        public DateOnly? FechaVencimiento { get; set; }
        public int CantidadEnvases { get; set; }
        public decimal CostoUnitario { get; set; }
        public int EnvasesActivos { get; set; }
        public decimal CantidadRestanteTotal { get; set; }
        public bool EstaVencido { get; set; }
        public bool ProximoAVencer { get; set; }
    }

    public class AltaInsumoIndividualDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar un tipo de insumo.")]
        public int IdTipoInsumo { get; set; }

        public DateOnly? FechaApertura { get; set; }

        [Range(typeof(decimal), "0.001", "999999999", ErrorMessage = "La cantidad restante debe ser mayor a 0.")]
        public decimal CantidadRestante { get; set; }

        [StringLength(30)]
        public string? Estado { get; set; }

        [StringLength(80)]
        public string? NroLote { get; set; }

        public DateOnly FechaIngreso { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        public DateOnly? FechaVencimiento { get; set; }

        [Range(typeof(decimal), "0.01", "999999999999", ErrorMessage = "El costo unitario debe ser mayor a 0.")]
        public decimal CostoUnitario { get; set; }

        public DateOnly FechaCompra { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [StringLength(120)]
        public string? Comprobante { get; set; }

        [StringLength(150)]
        public string? Proveedor { get; set; }

        public string? Motivo { get; set; }
    }

    public class ModificarInsumoDto
    {
        public int IdInsumo { get; set; }
        public DateOnly? FechaApertura { get; set; }
        public decimal CantidadRestante { get; set; }

        [Required]
        [StringLength(30)]
        public string Estado { get; set; } = EstadosInsumo.Cerrado;

        public string? MotivoAjuste { get; set; }
    }

    public class InsumoResumenVm
    {
        public int IdInsumo { get; set; }
        public int IdLote { get; set; }
        public string? NroLote { get; set; }
        public int IdTipoInsumo { get; set; }
        public string TipoInsumoNombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string UnidadMedida { get; set; } = string.Empty;
        public decimal ContenidoNeto { get; set; }
        public DateOnly FechaIngreso { get; set; }
        public DateOnly? FechaVencimiento { get; set; }
        public DateOnly? FechaApertura { get; set; }
        public decimal CantidadRestante { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string? Proveedor { get; set; }
        public string? Comprobante { get; set; }
        public bool ProximoAVencer { get; set; }
        public bool Vencido { get; set; }
    }

    public class RegistrarMovimientoDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar un insumo.")]
        public int IdInsumo { get; set; }

        [Required(ErrorMessage = "El tipo de movimiento es obligatorio.")]
        [StringLength(40)]
        public string TipoMovimiento { get; set; } = TiposMovimientoInventario.Consumo;

        public decimal Cantidad { get; set; }

        public string? Motivo { get; set; }
    }

    public class MovimientoResumenVm
    {
        public int IdMovimiento { get; set; }
        public int IdInsumo { get; set; }
        public string TipoInsumoNombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string UnidadMedida { get; set; } = string.Empty;
        public string? NroLote { get; set; }
        public string UsuarioNombre { get; set; } = string.Empty;
        public DateTime Fecha { get; set; }
        public string TipoMovimiento { get; set; } = string.Empty;
        public decimal Cantidad { get; set; }
        public string? Motivo { get; set; }
    }

    public class ExistenciaTipoInsumoVm
    {
        public int IdTipoInsumo { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string UnidadMedida { get; set; } = string.Empty;
        public decimal ContenidoNeto { get; set; }
        public int StockMinimo { get; set; }
        public string EstadoTipoInsumo { get; set; } = string.Empty;
        public int TotalLotes { get; set; }
        public int EnvasesCerrados { get; set; }
        public int EnvasesAbiertos { get; set; }
        public int EnvasesDisponibles { get; set; }
        public int EnvasesPorVencer { get; set; }
        public decimal CantidadTotalRestante { get; set; }
        public bool BajoStock { get; set; }
        public DateOnly? ProximoVencimiento { get; set; }
    }

    public class StockTipoInsumoDetalleVm
    {
        public int IdTipoInsumo { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string UnidadMedida { get; set; } = string.Empty;
        public string EstadoTipoInsumo { get; set; } = EstadosRegistro.Activo;
        public decimal StockVigente { get; set; }
        public decimal StockVencido { get; set; }
        public int EnvasesVigentes { get; set; }
        public int EnvasesVencidos { get; set; }
    }
}

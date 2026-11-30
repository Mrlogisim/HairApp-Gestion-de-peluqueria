using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class PromocionFiltroDto
    {
        public string? Search { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public string? TipoDescuento { get; set; }
        public bool SoloVigentes { get; set; }
        public int Pagina { get; set; } = 1;
        public int CantidadPorPagina { get; set; } = 10;
    }

    public class PromocionServicioResumenVm
    {
        public int IdServicio { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public int Duracion { get; set; }
        public string Estado { get; set; } = string.Empty;
    }

    public class PromocionItemVm
    {
        public int IdPromocion { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public string TipoDescuento { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public DateOnly FechaInicio { get; set; }
        public DateOnly FechaFin { get; set; }
        public string Estado { get; set; } = string.Empty;
        public bool EstaVigenteHoy { get; set; }
        public int CantidadServicios { get; set; }
        public decimal BasePromocionable { get; set; }
        public decimal DescuentoEstimadoCombo { get; set; }
        public decimal ImporteFinalCombo { get; set; }
        public List<string> NombresServicios { get; set; } = new();
    }

    public class PromocionListadoVm
    {
        public List<PromocionItemVm> Items { get; set; } = new();
        public PromocionFiltroDto Filtro { get; set; } = new();
        public int TotalCount { get; set; }
        public int TotalPages { get; set; }
        public int TotalActivas { get; set; }
        public int TotalInactivas { get; set; }
        public int TotalVigentesHoy { get; set; }
    }

    public class PromocionCrearDto
    {
        [Required(ErrorMessage = "El nombre de la promoción es obligatorio.")]
        [StringLength(150, ErrorMessage = "El nombre no puede superar los 150 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(1000, ErrorMessage = "La descripción no puede superar los 1000 caracteres.")]
        public string? Descripcion { get; set; }

        [Required(ErrorMessage = "El tipo de descuento es obligatorio.")]
        [StringLength(30)]
        public string TipoDescuento { get; set; } = TiposDescuentoPromocion.Porcentual;

        [Range(typeof(decimal), "0.01", "999999999999", ErrorMessage = "El valor del descuento debe ser mayor a 0.")]
        public decimal Valor { get; set; }

        [Required(ErrorMessage = "La fecha de inicio es obligatoria.")]
        public DateOnly FechaInicio { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [Required(ErrorMessage = "La fecha de finalización es obligatoria.")]
        public DateOnly FechaFin { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [StringLength(30)]
        public string Estado { get; set; } = EstadosRegistro.Activo;

        public List<int> ServiciosIds { get; set; } = new();
    }

    public class PromocionEditarDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de promoción inválido.")]
        public int IdPromocion { get; set; }

        [Required(ErrorMessage = "El nombre de la promoción es obligatorio.")]
        [StringLength(150, ErrorMessage = "El nombre no puede superar los 150 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [StringLength(1000, ErrorMessage = "La descripción no puede superar los 1000 caracteres.")]
        public string? Descripcion { get; set; }

        [Required(ErrorMessage = "El tipo de descuento es obligatorio.")]
        [StringLength(30)]
        public string TipoDescuento { get; set; } = TiposDescuentoPromocion.Porcentual;

        [Range(typeof(decimal), "0.01", "999999999999", ErrorMessage = "El valor del descuento debe ser mayor a 0.")]
        public decimal Valor { get; set; }

        [Required(ErrorMessage = "La fecha de inicio es obligatoria.")]
        public DateOnly FechaInicio { get; set; }

        [Required(ErrorMessage = "La fecha de finalización es obligatoria.")]
        public DateOnly FechaFin { get; set; }

        [Required(ErrorMessage = "El estado es obligatorio.")]
        [StringLength(30)]
        public string Estado { get; set; } = EstadosRegistro.Activo;

        public List<int> ServiciosIds { get; set; } = new();
    }

    public class PromocionDetalleVm
    {
        public int IdPromocion { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public string TipoDescuento { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public DateOnly FechaInicio { get; set; }
        public DateOnly FechaFin { get; set; }
        public string Estado { get; set; } = string.Empty;
        public bool EstaVigenteHoy { get; set; }
        public List<PromocionServicioResumenVm> Servicios { get; set; } = new();
        public decimal BasePromocionable { get; set; }
        public decimal DescuentoEstimadoCombo { get; set; }
        public decimal ImporteFinalCombo { get; set; }
        public int CantidadAsignacionesClientes { get; set; }
        public bool TieneAsignacionesConTurnoOConsumidas { get; set; }
    }

    public class ServicioPromocionResumenVm
    {
        public int IdPromocion { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string TipoDescuento { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public DateOnly FechaInicio { get; set; }
        public DateOnly FechaFin { get; set; }
        public string Estado { get; set; } = string.Empty;
        public int CantidadServiciosCombo { get; set; }
    }

    public class ServicioInsumoInputVm
    {
        public int IdTipoInsumo { get; set; }
        public decimal CantidadEstimada { get; set; }
    }

    public class ServicioInsumoResumenVm
    {
        public int IdTipoInsumo { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string UnidadMedida { get; set; } = string.Empty;
        public decimal CantidadEstimada { get; set; }
    }

    // ------------------------------------------------------------------
    // DTOs reutilizables de evaluación y cálculo de promociones (Turnos / Ventas)
    // ------------------------------------------------------------------
    public class ServicioSolicitadoDto
    {
        public int IdServicio { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public decimal Precio { get; set; }
    }

    public class ContextoEvaluacionPromocionDto
    {
        public DateOnly FechaPrestacion { get; set; }
        public List<ServicioSolicitadoDto> ServiciosSolicitados { get; set; } = new();
        public int? IdCliente { get; set; }
        public bool RequiereAsignacionCliente { get; set; }
        public IReadOnlyCollection<DayOfWeek>? DiasSemanaPermitidos { get; set; }
    }

    public class ResultadoValidacionCondicionVm
    {
        public string Codigo { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public bool Cumplida { get; set; }
        public string? MotivoRechazo { get; set; }
    }

    public class ResultadoCalculoDescuentoVm
    {
        public bool EsValido { get; set; }
        public string? MotivoError { get; set; }
        public decimal SubtotalGeneral { get; set; }
        public decimal BasePromocionable { get; set; }
        public decimal ImporteDescuento { get; set; }
        public decimal ImporteFinal { get; set; }
        public List<int> ServiciosBeneficiadosIds { get; set; } = new();
    }

    public class ResultadoEvaluacionPromocionVm
    {
        public int IdPromocion { get; set; }
        public string NombrePromocion { get; set; } = string.Empty;
        public string TipoDescuento { get; set; } = string.Empty;
        public decimal ValorDescuento { get; set; }
        public bool EsAplicable { get; set; }
        public List<ResultadoValidacionCondicionVm> Condiciones { get; set; } = new();
        public List<string> MotivosRechazo { get; set; } = new();
        public List<ServicioSolicitadoDto> ServiciosBeneficiados { get; set; } = new();
        public List<ServicioSolicitadoDto> ServiciosExcluidos { get; set; } = new();
        public decimal SubtotalServiciosSolicitados { get; set; }
        public decimal BasePromocionable { get; set; }
        public decimal ImporteDescuento { get; set; }
        public decimal ImporteFinal { get; set; }
        public int? IdClientePromocionDisponible { get; set; }
    }

    public class ResultadoPromocionesAplicablesVm
    {
        public DateOnly FechaPrestacion { get; set; }
        public decimal SubtotalSinDescuento { get; set; }
        public int MaximoPromocionesPorTurno { get; set; } = 1;
        public List<ResultadoEvaluacionPromocionVm> PromocionesAplicables { get; set; } = new();
        public List<ResultadoEvaluacionPromocionVm> PromocionesNoAplicables { get; set; } = new();
    }

    public class SimularPromocionRequestDto
    {
        public DateOnly FechaPrestacion { get; set; } = DateOnly.FromDateTime(DateTime.Today);
        public List<int> ServiciosIds { get; set; } = new();
        public int? IdPromocion { get; set; }
    }
}

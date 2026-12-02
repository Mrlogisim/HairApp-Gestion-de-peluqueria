using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class ActorTurnoContexto
    {
        public int IdUsuario { get; set; }
        public string NombreUsuario { get; set; } = string.Empty;
        public bool EsAdministrador { get; set; }
        public bool TienePermisoGlobal { get; set; }
        public int? IdPeluqueroPropio { get; set; }
        public bool PuedeGestionarTodos => EsAdministrador || TienePermisoGlobal;
    }

    public class TurnoFiltroDto
    {
        public DateOnly? FechaDesde { get; set; }
        public DateOnly? FechaHasta { get; set; }
        public int? IdPeluquero { get; set; }
        public int? IdCliente { get; set; }
        public string? ClienteSearch { get; set; }
        public int? IdServicio { get; set; }
        public string Estado { get; set; } = "Todos";
        public int Pagina { get; set; } = 1;
        public int CantidadPorPagina { get; set; } = 15;
    }

    public class AsignacionServicioPeluqueroDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar un servicio válido.")]
        public int IdServicio { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Debe asignar un peluquero válido para cada servicio.")]
        public int IdPeluquero { get; set; }
    }

    public class TurnoCrearDto
    {
        public bool EsAtencionEspontanea { get; set; }

        [Range(1, 20, ErrorMessage = "La cantidad de personas debe ser al menos 1.")]
        public int CantidadPersonas { get; set; } = 1;

        public int? IdClienteExistente { get; set; }

        [StringLength(100, ErrorMessage = "El nombre del cliente no puede superar los 100 caracteres.")]
        public string? ClienteNombre { get; set; }

        [StringLength(100, ErrorMessage = "El apellido del cliente no puede superar los 100 caracteres.")]
        public string? ClienteApellido { get; set; }

        [StringLength(30, ErrorMessage = "El teléfono no puede superar los 30 caracteres.")]
        public string? ClienteTelefono { get; set; }

        [StringLength(20, ErrorMessage = "El DNI no puede superar los 20 caracteres.")]
        public string? ClienteDni { get; set; }

        [Required(ErrorMessage = "La fecha del turno es obligatoria.")]
        public DateOnly Fecha { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [Required(ErrorMessage = "La hora de inicio es obligatoria.")]
        public TimeOnly HoraInicio { get; set; } = new TimeOnly(9, 0);

        public TimeOnly? HoraFinManual { get; set; }

        public bool ConfirmarDuracionMenor { get; set; }

        [StringLength(1000, ErrorMessage = "La observación no puede superar los 1000 caracteres.")]
        public string? Observacion { get; set; }

        public int? IdPromocionSeleccionada { get; set; }

        public List<AsignacionServicioPeluqueroDto> Asignaciones { get; set; } = new();
    }

    public class TurnoEditarDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de turno inválido.")]
        public int IdTurno { get; set; }

        [Range(1, 20, ErrorMessage = "La cantidad de personas debe ser al menos 1.")]
        public int CantidadPersonas { get; set; } = 1;

        public int? IdClienteExistente { get; set; }

        [StringLength(100, ErrorMessage = "El nombre del cliente no puede superar los 100 caracteres.")]
        public string? ClienteNombre { get; set; }

        [StringLength(100, ErrorMessage = "El apellido del cliente no puede superar los 100 caracteres.")]
        public string? ClienteApellido { get; set; }

        [StringLength(30, ErrorMessage = "El teléfono no puede superar los 30 caracteres.")]
        public string? ClienteTelefono { get; set; }

        [StringLength(20, ErrorMessage = "El DNI no puede superar los 20 caracteres.")]
        public string? ClienteDni { get; set; }

        [Required(ErrorMessage = "La fecha del turno es obligatoria.")]
        public DateOnly Fecha { get; set; }

        [Required(ErrorMessage = "La hora de inicio es obligatoria.")]
        public TimeOnly HoraInicio { get; set; }

        public TimeOnly? HoraFinManual { get; set; }

        public bool ConfirmarDuracionMenor { get; set; }

        [StringLength(1000, ErrorMessage = "La observación no puede superar los 1000 caracteres.")]
        public string? Observacion { get; set; }

        public int? IdPromocionSeleccionada { get; set; }

        public List<AsignacionServicioPeluqueroDto> Asignaciones { get; set; } = new();
    }

    public class TurnoRegistrarFinalizacionDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de turno inválido.")]
        public int IdTurno { get; set; }

        [Required(ErrorMessage = "La fecha real de finalización es obligatoria.")]
        public DateOnly FechaFinReal { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [Required(ErrorMessage = "La hora real de finalización es obligatoria.")]
        public TimeOnly HoraFinReal { get; set; }

        public int? IdPromocionAplicar { get; set; }

        [Range(typeof(decimal), "0", "999999999999", ErrorMessage = "La seña no puede ser negativa.")]
        public decimal Sena { get; set; }

        [StringLength(120, ErrorMessage = "El comprobante no puede superar los 120 caracteres.")]
        public string? Comprobante { get; set; }

        [StringLength(1000, ErrorMessage = "La observación final no puede superar los 1000 caracteres.")]
        public string? ObservacionFinal { get; set; }
    }

    public class TurnoSimulacionRequestDto
    {
        public int? IdTurnoExcluir { get; set; }
        public bool EsAtencionEspontanea { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly? HoraInicio { get; set; }
        public TimeOnly? HoraFinManual { get; set; }
        public int? IdClienteExistente { get; set; }
        public int? IdPromocionSeleccionada { get; set; }
        public List<AsignacionServicioPeluqueroDto> Asignaciones { get; set; } = new();
    }

    public class TurnoInsumoRequeridoVm
    {
        public int IdTipoInsumo { get; set; }
        public string NombreTipoInsumo { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string UnidadMedida { get; set; } = string.Empty;
        public decimal CantidadRequerida { get; set; }
        public decimal StockDisponible { get; set; }
        public decimal StockVencido { get; set; }
        public bool StockSuficiente { get; set; }
        public bool SinRecetaDefinida { get; set; }
    }

    public static class EstadosDisponibilidadServicio
    {
        public const string Disponible = "Disponible";
        public const string NoDisponible = "NoDisponible";
        public const string ConsultarHorario = "ConsultarHorario";
    }

    public class ServicioDisponibilidadRequestDto
    {
        public DateOnly? Fecha { get; set; }
        public TimeOnly? HoraInicio { get; set; }
        public TimeOnly? HoraFinManual { get; set; }
        public int? IdTurnoExcluir { get; set; }
        public bool EsAtencionEspontanea { get; set; }
        public List<AsignacionServicioPeluqueroDto> AsignacionesSeleccionadas { get; set; } = new();
    }

    public class ServicioDisponibilidadItemVm
    {
        public int IdServicio { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public int Duracion { get; set; }
        public string Descripcion { get; set; } = string.Empty;

        public string EstadoDisponibilidad { get; set; } = EstadosDisponibilidadServicio.ConsultarHorario;
        public string EtiquetaDisponibilidad { get; set; } = "Consultar horario";
        public List<string> MotivosIndisponibilidad { get; set; } = new();
        public string MensajeIndisponibilidad { get; set; } = string.Empty;

        public bool InsumosOk { get; set; } = true;
        public bool PeluquerosHabilitadosOk { get; set; } = true;
        public bool? HorarioPeluqueroOk { get; set; }
        public bool EquipamientoOk { get; set; } = true;

        public int CantidadPeluquerosHabilitados { get; set; }
        public int CantidadPeluquerosDisponibles { get; set; }
        public List<PeluqueroConDisponibilidadVm> Peluqueros { get; set; } = new();

        public bool RequiereInsumos { get; set; }
        public bool TieneLotesVencidosRelevantes { get; set; }
        public bool EsEstimacionFuturaInsumos { get; set; }
    }

    public class CatalogoServiciosDisponibilidadVm
    {
        public DateOnly FechaEvaluada { get; set; }
        public TimeOnly? HoraInicioEvaluada { get; set; }
        public TimeOnly? HoraFinEvaluada { get; set; }
        public bool HorarioEvaluado { get; set; }
        public bool EsReservaFutura { get; set; }
        public List<ServicioDisponibilidadItemVm> Servicios { get; set; } = new();
    }

    public class PromocionPendienteClienteVm
    {
        public int IdPromocion { get; set; }
        public string NombrePromocion { get; set; } = string.Empty;
        public string TipoDescuento { get; set; } = string.Empty;
        public decimal ValorDescuento { get; set; }
        public decimal ImporteDescuentoEstimado { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class TurnoEquipamientoRequeridoVm
    {
        public int IdEquipamiento { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Marca { get; set; }
        public string? NroSerie { get; set; }
        public int CantidadRequerida { get; set; }
        public int CantidadTotalInventario { get; set; }
    }

    public class TurnoSimulacionResultadoVm
    {
        public bool Valido { get; set; }
        public int DuracionTotalMinutos { get; set; }
        public TimeOnly? HoraInicioEvaluada { get; set; }
        public TimeOnly? HoraFinCalculada { get; set; }
        public TimeOnly? HoraFinEfectiva { get; set; }
        public bool HoraFinMenorQueDuracionCalculada { get; set; }
        public decimal Subtotal { get; set; }
        public decimal Descuento { get; set; }
        public decimal TotalEstimado { get; set; }
        public ResultadoPromocionesAplicablesVm? EvaluacionPromociones { get; set; }
        public ResultadoEvaluacionPromocionVm? PromocionSeleccionadaEvaluada { get; set; }
        public bool StockInsumosSuficiente { get; set; } = true;
        public bool EsReservaFutura { get; set; }
        public bool PromocionSeleccionadaInvalidada { get; set; }
        public string? MotivoPromocionInvalidada { get; set; }
        public List<PromocionPendienteClienteVm> PromocionesPendientesCliente { get; set; } = new();
        public List<string> MensajesDisponibilidad { get; set; } = new();
        public List<string> ConflictosEquipamiento { get; set; } = new();
        public List<string> ConflictosInsumos { get; set; } = new();
        public List<string> AdvertenciasInsumos { get; set; } = new();
        public List<TurnoInsumoRequeridoVm> InsumosRequeridos { get; set; } = new();
        public List<TurnoEquipamientoRequeridoVm> EquipamientosRequeridos { get; set; } = new();
    }

    public class ClienteBusquedaItemVm
    {
        public int IdCliente { get; set; }
        public int IdUsuario { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Apellido { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string? Dni { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public bool TieneCuentaWeb { get; set; }
    }

    public class ServicioSelectorItemVm
    {
        public int IdServicio { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public int Duracion { get; set; }
        public string Descripcion { get; set; } = string.Empty;
    }

    public class PeluqueroConDisponibilidadVm
    {
        public int IdPeluquero { get; set; }
        public int IdUsuario { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string? FotoPerfil { get; set; }
        public bool TieneAgendaVigente { get; set; }
        public bool DisponibleEnHorario { get; set; }
        public string? MotivoNoDisponible { get; set; }
    }

    public class PeluqueroServicioDisponibilidadVm
    {
        public int IdServicio { get; set; }
        public string NombreServicio { get; set; } = string.Empty;
        public List<PeluqueroConDisponibilidadVm> Peluqueros { get; set; } = new();
    }

    public class HorarioDisponibleSlotVm
    {
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public string Etiqueta { get; set; } = string.Empty;
        public bool Disponible { get; set; }
        public string? MotivoNoDisponible { get; set; }
    }

    public class TurnoDetalleServicioVm
    {
        public int IdServicio { get; set; }
        public string NombreServicio { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public int Duracion { get; set; }
        public int IdPeluquero { get; set; }
        public string NombrePeluquero { get; set; } = string.Empty;
    }

    public class VentaDetalleItemVm
    {
        public int IdVentaDetalle { get; set; }
        public int IdServicio { get; set; }
        public string NombreServicio { get; set; } = string.Empty;
        public decimal PrecioServicio { get; set; }
    }

    public class VentaTurnoResumenVm
    {
        public int IdVentaTurno { get; set; }
        public string? Comprobante { get; set; }
        public decimal Sena { get; set; }
        public DateTime FechaHoraUtc { get; set; }
        public DateTime FechaHoraLocal { get; set; }
        public decimal Subtotal { get; set; }
        public decimal Descuento { get; set; }
        public decimal Total { get; set; }
        public string Estado { get; set; } = string.Empty;
        public List<VentaDetalleItemVm> Detalles { get; set; } = new();
    }

    public class TurnoItemVm
    {
        public int IdTurno { get; set; }
        public int IdCliente { get; set; }
        public string ClienteNombreCompleto { get; set; } = string.Empty;
        public string? ClienteDni { get; set; }
        public string? ClienteTelefono { get; set; }
        public bool ClienteTieneCuentaWeb { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string SituacionTemporal { get; set; } = string.Empty;
        public string? Observacion { get; set; }
        public decimal ImporteEstimado { get; set; }
        public decimal DescuentoEstimado { get; set; }
        public decimal ImporteFinal { get; set; }
        public bool TieneVentaRegistrada { get; set; }
        public List<TurnoDetalleServicioVm> Detalles { get; set; } = new();
        public List<int> PeluquerosIds { get; set; } = new();
        public bool PuedeVer { get; set; }
        public bool PuedeModificar { get; set; }
        public bool PuedeCancelar { get; set; }
        public bool PuedeRegistrar { get; set; }
        public bool PuedeConfirmar { get; set; }
        public bool PuedeIniciar { get; set; }
        public bool PuedeMarcarAusente { get; set; }
    }

    public class TurnoListadoVm
    {
        public List<TurnoItemVm> Items { get; set; } = new();
        public TurnoFiltroDto Filtro { get; set; } = new();
        public int TotalCount { get; set; }
        public int TotalPages { get; set; }
        public int TurnosHoyCount { get; set; }
        public int ActivosHoyCount { get; set; }
        public int EnProcesoCount { get; set; }
        public int ConcluidosHoyCount { get; set; }
        public List<PeluqueroDisponibleResumenVm> PeluquerosFiltro { get; set; } = new();
        public List<ClienteBusquedaItemVm> ClientesFiltro { get; set; } = new();
        public List<ServicioSelectorItemVm> ServiciosFiltro { get; set; } = new();
        public ActorTurnoContexto Actor { get; set; } = new();
    }

    public class TurnoDetalleVm
    {
        public TurnoItemVm Turno { get; set; } = new();
        public int DuracionTotalMinutos { get; set; }
        public int CantidadPersonasAdmitida { get; set; } = 1;
        public string? ClienteEmail { get; set; }
        public List<TurnoInsumoRequeridoVm> InsumosRequeridos { get; set; } = new();
        public List<TurnoEquipamientoRequeridoVm> EquipamientosRequeridos { get; set; } = new();
        public int? PromocionAsociadaId { get; set; }
        public string? PromocionAsociadaNombre { get; set; }
        public List<ResultadoEvaluacionPromocionVm> PromocionesElegibles { get; set; } = new();
        public VentaTurnoResumenVm? Venta { get; set; }
        public List<string> LimitacionesModelo { get; set; } = new();
    }

    public class TurnoRegistrarPaginaVm
    {
        public TurnoDetalleVm Detalle { get; set; } = new();
        public TurnoRegistrarFinalizacionDto Input { get; set; } = new();
        public bool StockSuficienteTodosInsumos { get; set; }
        public List<string> InsumosConRecetaCero { get; set; } = new();
        public ResultadoPromocionesAplicablesVm PromocionesAplicables { get; set; } = new();
    }

    public class TurnoFormularioPaginaVm
    {
        public bool EsEdicion { get; set; }
        public bool EsAtencionEspontanea { get; set; }
        public bool TieneHoraInicioDefinida { get; set; }
        public int IdTurnoEditar { get; set; }
        public string? EstadoActual { get; set; }
        public TurnoCrearDto InputCrear { get; set; } = new();
        public TurnoEditarDto InputEditar { get; set; } = new();
        public List<ServicioSelectorItemVm> ServiciosActivos { get; set; } = new();
        public List<PeluqueroDisponibleResumenVm> PeluquerosActivos { get; set; } = new();
        public List<ClienteBusquedaItemVm> ClientesIniciales { get; set; } = new();
        public CatalogoServiciosDisponibilidadVm? CatalogoInicial { get; set; }
        public TurnoSimulacionResultadoVm? SimulacionInicial { get; set; }
        public ActorTurnoContexto Actor { get; set; } = new();
        public List<string> Advertencias { get; set; } = new();
    }

    public class CalendarioFranjaLaboralVm
    {
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public string TipoTurno { get; set; } = string.Empty;
    }

    public class CalendarioExcepcionVm
    {
        public int IdExcepcion { get; set; }
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class CalendarioPeluqueroDiaVm
    {
        public int IdPeluquero { get; set; }
        public string NombrePeluquero { get; set; } = string.Empty;
        public bool TieneAgendaVigente { get; set; }
        public bool EsDiaNoLaborable => FranjasLaborales.Count == 0;
        public List<CalendarioFranjaLaboralVm> FranjasLaborales { get; set; } = new();
        public List<CalendarioExcepcionVm> Excepciones { get; set; } = new();
        public List<TurnoItemVm> Turnos { get; set; } = new();
    }

    public class CalendarioDiaVm
    {
        public DateOnly Fecha { get; set; }
        public string DiaNombre { get; set; } = string.Empty;
        public bool EsHoy { get; set; }
        public List<CalendarioPeluqueroDiaVm> Peluqueros { get; set; } = new();
    }

    public class TurnoCalendarioVm
    {
        public DateOnly FechaReferencia { get; set; }
        public DateOnly FechaInicioRango { get; set; }
        public DateOnly FechaFinRango { get; set; }
        public string Vista { get; set; } = "semana";
        public int? IdPeluqueroSeleccionado { get; set; }
        public List<PeluqueroDisponibleResumenVm> PeluquerosDisponibles { get; set; } = new();
        public List<CalendarioDiaVm> Dias { get; set; } = new();
        public ActorTurnoContexto Actor { get; set; } = new();
    }
}

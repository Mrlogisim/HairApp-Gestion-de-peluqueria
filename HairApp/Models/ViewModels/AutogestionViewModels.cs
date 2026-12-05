using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class ClienteContextoAutenticadoVm
    {
        public int IdUsuario { get; set; }
        public int IdCliente { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Apellido { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? Dni { get; set; }
        public string? Telefono { get; set; }
        public DateOnly? FechaNacimiento { get; set; }
        public string? FotoPerfil { get; set; }
        public string Iniciales { get; set; } = "CL";
    }

    public class AutogestionTurnoResumenVm
    {
        public int IdTurno { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public string Estado { get; set; } = string.Empty;
        public string SituacionTemporal { get; set; } = string.Empty;
        public List<string> Servicios { get; set; } = new();
        public List<string> Profesionales { get; set; } = new();
        public decimal ImporteTotal { get; set; }
        public decimal Descuento { get; set; }
        public bool TieneVentaRegistrada { get; set; }
        public bool EsCotizacionEstimada { get; set; }
        public bool PuedeModificar { get; set; }
        public bool PuedeCancelar { get; set; }
        public bool PuedeResenar { get; set; }
        public bool YaTieneResena { get; set; }
        public string? Observacion { get; set; }
    }

    public class AutogestionPromocionVm
    {
        public int IdPromocion { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public string TipoDescuento { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public string EtiquetaDescuento { get; set; } = string.Empty;
        public DateOnly FechaInicio { get; set; }
        public DateOnly FechaFin { get; set; }
        public List<string> ServiciosIncluidos { get; set; } = new();
        public bool RequiereComboCompleto { get; set; }
        public bool EsPersonalizada { get; set; }
        public string EstadoBeneficio { get; set; } = string.Empty;
        public DateOnly? FechaAsignacion { get; set; }
        public int? IdTurnoAsociado { get; set; }
        public bool EsVigenteHoy { get; set; }
    }

    public class AutogestionHistorialServicioItemVm
    {
        public int IdTurno { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public string EstadoTurno { get; set; } = string.Empty;
        public bool FueRealizado { get; set; }
        public List<string> Servicios { get; set; } = new();
        public List<string> Profesionales { get; set; } = new();
        public decimal Importe { get; set; }
        public decimal Descuento { get; set; }
        public bool EsImporteDefinitivo { get; set; }
        public string? PromocionAplicada { get; set; }
        public bool PuedeResenar { get; set; }
        public bool YaTieneResena { get; set; }
    }

    public class AutogestionDashboardVm
    {
        public ClienteContextoAutenticadoVm Cliente { get; set; } = new();
        public AutogestionTurnoResumenVm? ProximoTurno { get; set; }
        public List<AutogestionTurnoResumenVm> ProximosTurnos { get; set; } = new();
        public List<AutogestionPromocionVm> PromocionesDisponibles { get; set; } = new();
        public List<AutogestionHistorialServicioItemVm> UltimosServiciosRealizados { get; set; } = new();
        public List<TurnoPendienteResenaVm> TurnosPendientesResena { get; set; } = new();
        public int TotalTurnosActivos { get; set; }
        public int TotalTurnosConcluidos { get; set; }
    }

    public class AutogestionPerfilVm
    {
        public ClienteContextoAutenticadoVm Cliente { get; set; } = new();
        public DateTime? FechaAltaPresencialUtc { get; set; }
        public DateTime? FechaAltaUsuarioWebUtc { get; set; }
        public int CantidadTurnosTotales { get; set; }
        public int CantidadTurnosConcluidos { get; set; }
        public AutogestionEditarPerfilDto Editar { get; set; } = new();
    }

    public class AutogestionEditarPerfilDto
    {
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre no puede superar los 100 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(100, ErrorMessage = "El apellido no puede superar los 100 caracteres.")]
        public string Apellido { get; set; } = string.Empty;

        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [StringLength(30, MinimumLength = 6, ErrorMessage = "Ingresá un teléfono válido.")]
        public string Telefono { get; set; } = string.Empty;

        [Required(ErrorMessage = "La fecha de nacimiento es obligatoria.")]
        public DateOnly FechaNacimiento { get; set; }

        [StringLength(512, ErrorMessage = "La ruta o URL de la foto de perfil no puede superar los 512 caracteres.")]
        public string? FotoPerfil { get; set; }
    }

    public class AutogestionSolicitarCambioCorreoDto
    {
        [Required(ErrorMessage = "Ingresá el nuevo correo electrónico.")]
        [EmailAddress(ErrorMessage = "Ingresá un correo electrónico válido.")]
        public string NuevoEmail { get; set; } = string.Empty;

        [Required(ErrorMessage = "Ingresá tu contraseña actual para autorizar el cambio.")]
        [DataType(DataType.Password)]
        public string PasswordActual { get; set; } = string.Empty;
    }

    public class AutogestionCambiarContrasenaDto
    {
        [Required(ErrorMessage = "Ingresá tu contraseña actual.")]
        [DataType(DataType.Password)]
        public string PasswordActual { get; set; } = string.Empty;

        [Required(ErrorMessage = "Ingresá la nueva contraseña.")]
        [StringLength(100, MinimumLength = 6, ErrorMessage = "La nueva contraseña debe tener al menos 6 caracteres.")]
        [DataType(DataType.Password)]
        public string NuevaPassword { get; set; } = string.Empty;

        [Required(ErrorMessage = "Confirmá la nueva contraseña.")]
        [Compare(nameof(NuevaPassword), ErrorMessage = "Las contraseñas no coinciden.")]
        [DataType(DataType.Password)]
        public string ConfirmarNuevaPassword { get; set; } = string.Empty;
    }

    public class AutogestionBajaVoluntariaDto
    {
        [Required(ErrorMessage = "Ingresá tu contraseña actual para confirmar la baja.")]
        [DataType(DataType.Password)]
        public string PasswordActual { get; set; } = string.Empty;

        [StringLength(250, ErrorMessage = "El motivo no puede superar los 250 caracteres.")]
        public string? Motivo { get; set; }

        public bool ConfirmacionExpresa { get; set; }
    }

    public class AutogestionConfiguracionCuentaVm
    {
        public ClienteContextoAutenticadoVm Cliente { get; set; } = new();
        public bool TieneTurnosActivos { get; set; }
        public int CantidadTurnosActivos { get; set; }
        public int DiasRestablecimientoCuenta { get; set; } = 30;
        public DateTime? FechaAltaPresencialUtc { get; set; }
        public DateTime? FechaAltaUsuarioWebUtc { get; set; }
        public AutogestionSolicitarCambioCorreoDto CambioCorreo { get; set; } = new();
        public AutogestionCambiarContrasenaDto CambioPassword { get; set; } = new();
        public AutogestionBajaVoluntariaDto BajaVoluntaria { get; set; } = new();
    }

    public class AutogestionReservaTurnoDto
    {
        [Required(ErrorMessage = "Seleccioná una fecha válida.")]
        public DateOnly Fecha { get; set; }

        [Required(ErrorMessage = "Seleccioná un horario de inicio.")]
        public TimeOnly HoraInicio { get; set; }

        public int? IdPromocionSeleccionada { get; set; }

        [StringLength(1000, ErrorMessage = "Las observaciones no pueden superar los 1000 caracteres.")]
        public string? Observacion { get; set; }

        [MinLength(1, ErrorMessage = "Seleccioná al menos un servicio con su profesional.")]
        public List<AsignacionServicioPeluqueroDto> Asignaciones { get; set; } = new();
    }

    public class AutogestionModificarTurnoDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Turno inválido.")]
        public int IdTurno { get; set; }

        [Required(ErrorMessage = "Seleccioná una fecha válida.")]
        public DateOnly Fecha { get; set; }

        [Required(ErrorMessage = "Seleccioná un horario de inicio.")]
        public TimeOnly HoraInicio { get; set; }

        public int? IdPromocionSeleccionada { get; set; }

        [StringLength(1000, ErrorMessage = "Las observaciones no pueden superar los 1000 caracteres.")]
        public string? Observacion { get; set; }

        [MinLength(1, ErrorMessage = "Seleccioná al menos un servicio con su profesional.")]
        public List<AsignacionServicioPeluqueroDto> Asignaciones { get; set; } = new();
    }

    public class AutogestionReservaPaginaVm
    {
        public bool EsEdicion { get; set; }
        public int IdTurnoEditar { get; set; }
        public string? EstadoActual { get; set; }
        public bool TieneHoraInicioDefinida { get; set; }
        public ClienteContextoAutenticadoVm Cliente { get; set; } = new();
        public AutogestionReservaTurnoDto InputCrear { get; set; } = new();
        public AutogestionModificarTurnoDto InputEditar { get; set; } = new();
        public List<PeluqueroDisponibleResumenVm> PeluquerosActivos { get; set; } = new();
        public CatalogoServiciosDisponibilidadVm? CatalogoInicial { get; set; }
        public TurnoSimulacionResultadoVm? SimulacionInicial { get; set; }
    }

    public class AutogestionTurnoFiltroDto
    {
        public string? Search { get; set; }
        public string? Estado { get; set; }
        public DateOnly? FechaDesde { get; set; }
        public DateOnly? FechaHasta { get; set; }
        public int? IdServicio { get; set; }
        public int Pagina { get; set; } = 1;
        public int CantidadPorPagina { get; set; } = 10;
    }

    public class AutogestionMisTurnosVm
    {
        public AutogestionTurnoFiltroDto Filtro { get; set; } = new();
        public List<AutogestionTurnoResumenVm> ProximosTurnos { get; set; } = new();
        public List<AutogestionTurnoResumenVm> TurnosListado { get; set; } = new();
        public List<ServicioSelectorItemVm> ServiciosFiltro { get; set; } = new();
        public int Pagina { get; set; } = 1;
        public int TotalPaginas { get; set; } = 1;
        public int TotalRegistros { get; set; }
    }

    public class AutogestionCalendarioEventoVm
    {
        public int IdTurno { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string FechaIso { get; set; } = string.Empty;
        public string HoraInicio { get; set; } = string.Empty;
        public string HoraFin { get; set; } = string.Empty;
        public string Estado { get; set; } = string.Empty;
        public string ColorCss { get; set; } = string.Empty;
        public string ServiciosResumen { get; set; } = string.Empty;
        public string ProfesionalesResumen { get; set; } = string.Empty;
        public string UrlDetalle { get; set; } = string.Empty;
    }

    public class AutogestionDetalleTurnoVm
    {
        public TurnoDetalleVm Detalle { get; set; } = new();
        public string? PromocionTrazableAuditoria { get; set; }
        public DateTime? FechaRegistroAuditoriaUtc { get; set; }
        public bool PuedeModificar { get; set; }
        public bool PuedeCancelar { get; set; }
        public bool PuedeResenar { get; set; }
        public bool YaTieneResena { get; set; }
    }

    public class AutogestionMisPromocionesVm
    {
        public List<AutogestionPromocionVm> PromocionesGenerales { get; set; } = new();
        public List<AutogestionPromocionVm> BeneficiosDisponibles { get; set; } = new();
        public List<AutogestionPromocionVm> HistorialBeneficios { get; set; } = new();
    }
}

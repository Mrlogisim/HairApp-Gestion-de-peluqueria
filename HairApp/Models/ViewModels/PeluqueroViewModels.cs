using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class PeluqueroFiltroDto
    {
        public string? Search { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public int? IdServicio { get; set; }
        public int Pagina { get; set; } = 1;
        public int CantidadPorPagina { get; set; } = 10;
    }

    public class PeluqueroServicioResumenVm
    {
        public int IdServicio { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public int Duracion { get; set; }
        public string Estado { get; set; } = string.Empty;
    }

    public class PeluqueroItemVm
    {
        public int IdPeluquero { get; set; }
        public int IdUsuario { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string? Dni { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public string? FotoPerfil { get; set; }
        public decimal Comision { get; set; }
        public DateOnly? FechaContratacion { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public int CantidadServicios { get; set; }
        public List<string> NombresServicios { get; set; } = new();
        public bool TieneAgendaVigente { get; set; }
        public int CantidadAgendasActivas { get; set; }
        public int CantidadAgendasTotal { get; set; }
        public string SituacionAgendaResumen { get; set; } = "Sin agenda";
    }

    public class PeluqueroListadoVm
    {
        public List<PeluqueroItemVm> Items { get; set; } = new();
        public PeluqueroFiltroDto Filtro { get; set; } = new();
        public int TotalCount { get; set; }
        public int TotalPages { get; set; }
        public int TotalActivos { get; set; }
        public int TotalInactivos { get; set; }
        public List<Servicio> ServiciosDisponibles { get; set; } = new();
    }

    public class HorarioSemanalItemVm
    {
        public int IdHorarioDetalle { get; set; }
        public short DiaSemana { get; set; }
        public string DiaNombre { get; set; } = string.Empty;
        public string TipoTurno { get; set; } = string.Empty;
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
    }

    public class ExcepcionHorarioItemVm
    {
        public int IdExcepcion { get; set; }
        public int IdAgenda { get; set; }
        public DateTime FechaDesdeLocal { get; set; }
        public DateTime FechaHastaLocal { get; set; }
        public DateTime FechaDesdeUtc { get; set; }
        public DateTime FechaHastaUtc { get; set; }
        public string Motivo { get; set; } = string.Empty;
    }

    public class AgendaPeluqueroResumenVm
    {
        public int IdAgenda { get; set; }
        public int IdPeluquero { get; set; }
        public DateOnly FechaDesde { get; set; }
        public DateOnly? FechaHasta { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public bool EstaVigenteHoy { get; set; }
        public string SituacionTemporal { get; set; } = SituacionTemporalAgenda.Vigente;
        public bool EsAgendaSinFechaFin => FechaHasta == null;
        public List<HorarioSemanalItemVm> HorariosSemanales { get; set; } = new();
        public List<ExcepcionHorarioItemVm> Excepciones { get; set; } = new();
    }

    public class PeluqueroDetalleVm
    {
        public int IdPeluquero { get; set; }
        public int IdUsuario { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Apellido { get; set; } = string.Empty;
        public string? Dni { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public string? FotoPerfil { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public DateOnly? FechaContratacion { get; set; }
        public string? Descripcion { get; set; }
        public decimal Comision { get; set; }
        public bool TieneAgendaVigente { get; set; }
        public int CantidadTurnosFuturosActivos { get; set; }
        public List<PeluqueroServicioResumenVm> Servicios { get; set; } = new();
        public List<AgendaPeluqueroResumenVm> Agendas { get; set; } = new();
    }

    public class HorarioSemanalInputDto
    {
        public int IdHorarioDetalle { get; set; }

        [Range(1, 7, ErrorMessage = "El día de la semana debe estar entre Lunes (1) y Domingo (7).")]
        public short DiaSemana { get; set; }

        [Required(ErrorMessage = "El tipo de turno es obligatorio.")]
        [StringLength(30)]
        public string TipoTurno { get; set; } = TiposTurnoHorario.Maniana;

        [Required(ErrorMessage = "La hora de inicio es obligatoria.")]
        public TimeOnly HoraInicio { get; set; }

        [Required(ErrorMessage = "La hora de fin es obligatoria.")]
        public TimeOnly HoraFin { get; set; }
    }

    public class ExcepcionHorarioInputDto
    {
        public DateTime FechaDesde { get; set; }
        public DateTime FechaHasta { get; set; }

        [StringLength(150, ErrorMessage = "El motivo no puede superar los 150 caracteres.")]
        public string Motivo { get; set; } = string.Empty;
    }

    public class PeluqueroCrearDto
    {
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre no puede superar los 100 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(100, ErrorMessage = "El apellido no puede superar los 100 caracteres.")]
        public string Apellido { get; set; } = string.Empty;

        [Required(ErrorMessage = "El DNI es obligatorio.")]
        [StringLength(20, ErrorMessage = "El DNI no puede superar los 20 caracteres.")]
        public string Dni { get; set; } = string.Empty;

        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [StringLength(30, ErrorMessage = "El teléfono no puede superar los 30 caracteres.")]
        public string Telefono { get; set; } = string.Empty;

        [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
        [EmailAddress(ErrorMessage = "El formato del correo electrónico no es válido.")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "La contraseña inicial es obligatoria.")]
        [StringLength(100, MinimumLength = 6, ErrorMessage = "La contraseña inicial debe tener entre 6 y 100 caracteres.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Debe confirmar la contraseña inicial.")]
        [DataType(DataType.Password)]
        [Compare(nameof(Password), ErrorMessage = "Las contraseñas no coinciden.")]
        public string ConfirmPassword { get; set; } = string.Empty;

        [StringLength(30)]
        public string Estado { get; set; } = EstadosRegistro.Activo;

        [StringLength(512)]
        public string? FotoPerfil { get; set; }

        [DataType(DataType.Date)]
        public DateOnly? FechaContratacion { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [StringLength(1000)]
        public string? Descripcion { get; set; }

        [Range(typeof(decimal), "0", "100", ErrorMessage = "La comisión debe estar entre 0 y 100%.")]
        public decimal Comision { get; set; }

        public List<int> ServiciosIds { get; set; } = new();

        // Agenda laboral obligatoria en el alta (UC-28)
        [Required(ErrorMessage = "La fecha de inicio de la agenda es obligatoria.")]
        public DateOnly AgendaFechaDesde { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [Required(ErrorMessage = "La fecha de finalización de la agenda es obligatoria.")]
        public DateOnly? AgendaFechaHasta { get; set; }

        [StringLength(30)]
        public string AgendaEstado { get; set; } = EstadosRegistro.Activo;

        public List<HorarioSemanalInputDto> Horarios { get; set; } = new();
        public List<ExcepcionHorarioInputDto> ExcepcionesIniciales { get; set; } = new();
    }

    public class PeluqueroEditarDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de peluquero inválido.")]
        public int Id { get; set; }

        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre no puede superar los 100 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(100, ErrorMessage = "El apellido no puede superar los 100 caracteres.")]
        public string Apellido { get; set; } = string.Empty;

        [Required(ErrorMessage = "El DNI es obligatorio.")]
        [StringLength(20, ErrorMessage = "El DNI no puede superar los 20 caracteres.")]
        public string Dni { get; set; } = string.Empty;

        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [StringLength(30, ErrorMessage = "El teléfono no puede superar los 30 caracteres.")]
        public string Telefono { get; set; } = string.Empty;

        [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
        [EmailAddress(ErrorMessage = "El formato del correo electrónico no es válido.")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [StringLength(512)]
        public string? FotoPerfil { get; set; }

        public DateOnly? FechaContratacion { get; set; }

        [StringLength(1000)]
        public string? Descripcion { get; set; }

        [Range(typeof(decimal), "0", "100", ErrorMessage = "La comisión debe estar entre 0 y 100%.")]
        public decimal Comision { get; set; }

        public List<int> ServiciosIds { get; set; } = new();
    }

    public class PeluqueroEdicionPaginaVm
    {
        public PeluqueroEditarDto Peluquero { get; set; } = new();
        public string EstadoCuenta { get; set; } = EstadosRegistro.Activo;
        public List<Servicio> ServiciosDisponibles { get; set; } = new();
        public List<AgendaPeluqueroResumenVm> Agendas { get; set; } = new();
        public int CantidadTurnosFuturosActivos { get; set; }
    }

    public class PeluqueroPerfilEditarDto
    {
        [Required(ErrorMessage = "El nombre es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre no puede superar los 100 caracteres.")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El apellido es obligatorio.")]
        [StringLength(100, ErrorMessage = "El apellido no puede superar los 100 caracteres.")]
        public string Apellido { get; set; } = string.Empty;

        [Required(ErrorMessage = "El teléfono es obligatorio.")]
        [StringLength(30, ErrorMessage = "El teléfono no puede superar los 30 caracteres.")]
        public string Telefono { get; set; } = string.Empty;

        [Required(ErrorMessage = "El correo electrónico es obligatorio.")]
        [EmailAddress(ErrorMessage = "El formato del correo electrónico no es válido.")]
        [StringLength(254)]
        public string Email { get; set; } = string.Empty;

        [StringLength(512)]
        public string? FotoPerfil { get; set; }
    }

    public class PeluqueroMiPerfilVm
    {
        public int IdPeluquero { get; set; }
        public int IdUsuario { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public string? Dni { get; set; }
        public DateOnly? FechaContratacion { get; set; }
        public string? Descripcion { get; set; }
        public decimal Comision { get; set; }
        public PeluqueroPerfilEditarDto DatosPersonales { get; set; } = new();
        public List<PeluqueroServicioResumenVm> Servicios { get; set; } = new();
        public List<AgendaPeluqueroResumenVm> Agendas { get; set; } = new();
        public List<TurnoItemVm> TurnosHoy { get; set; } = new();
        public List<TurnoItemVm> ProximosTurnos { get; set; } = new();
        public List<TurnoItemVm> HistorialTurnosConcluidos { get; set; } = new();
    }

    public class AgendaCrearDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de peluquero inválido.")]
        public int IdPeluquero { get; set; }

        [Required(ErrorMessage = "La fecha de inicio de vigencia es obligatoria.")]
        public DateOnly FechaDesde { get; set; } = DateOnly.FromDateTime(DateTime.Today);

        [Required(ErrorMessage = "La fecha de finalización de la agenda es obligatoria.")]
        public DateOnly? FechaHasta { get; set; }

        [Required]
        [StringLength(30)]
        public string Estado { get; set; } = EstadosRegistro.Activo;

        public List<HorarioSemanalInputDto> Horarios { get; set; } = new();
    }

    public class AgendaEditarDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de agenda inválido.")]
        public int IdAgenda { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Identificador de peluquero inválido.")]
        public int IdPeluquero { get; set; }

        [Required(ErrorMessage = "La fecha de inicio de vigencia es obligatoria.")]
        public DateOnly FechaDesde { get; set; }

        public DateOnly? FechaHasta { get; set; }

        [Required]
        [StringLength(30)]
        public string Estado { get; set; } = EstadosRegistro.Activo;

        public List<HorarioSemanalInputDto> Horarios { get; set; } = new();
    }

    public class AgendaFormularioVm
    {
        public bool EsEdicion { get; set; }

        [Range(1, int.MaxValue, ErrorMessage = "Identificador de peluquero inválido.")]
        public int IdPeluquero { get; set; }

        public string NombrePeluquero { get; set; } = string.Empty;
        public string EstadoCuentaPeluquero { get; set; } = EstadosRegistro.Activo;

        public int IdAgenda { get; set; }
        public string? SituacionTemporalActual { get; set; }
        public bool EsAgendaLegacySinFechaHasta { get; set; }
        public int CantidadExcepcionesExistentes { get; set; }
        public int CantidadTurnosFuturosActivos { get; set; }

        [Required(ErrorMessage = "La fecha de inicio de vigencia es obligatoria.")]
        public DateOnly FechaDesde { get; set; }

        public DateOnly? FechaHasta { get; set; }

        [Required]
        [StringLength(30)]
        public string Estado { get; set; } = EstadosRegistro.Activo;

        public List<HorarioSemanalInputDto> Horarios { get; set; } = new();
    }

    public class ExcepcionCrearDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Debe seleccionar una agenda válida.")]
        public int IdAgenda { get; set; }

        public int IdPeluquero { get; set; }

        [Required(ErrorMessage = "La fecha y hora de inicio es obligatoria.")]
        public DateTime FechaDesde { get; set; }

        [Required(ErrorMessage = "La fecha y hora de finalización es obligatoria.")]
        public DateTime FechaHasta { get; set; }

        [Required(ErrorMessage = "El motivo de la excepción es obligatorio.")]
        [StringLength(150, ErrorMessage = "El motivo no puede superar los 150 caracteres.")]
        public string Motivo { get; set; } = string.Empty;
    }

    public class ExcepcionEditarDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de excepción inválido.")]
        public int IdExcepcion { get; set; }

        public int IdPeluquero { get; set; }

        [Required(ErrorMessage = "La fecha y hora de inicio es obligatoria.")]
        public DateTime FechaDesde { get; set; }

        [Required(ErrorMessage = "La fecha y hora de finalización es obligatoria.")]
        public DateTime FechaHasta { get; set; }

        [Required(ErrorMessage = "El motivo de la excepción es obligatorio.")]
        [StringLength(150, ErrorMessage = "El motivo no puede superar los 150 caracteres.")]
        public string Motivo { get; set; } = string.Empty;
    }

    // ------------------------------------------------------------------
    // Contratos reutilizables para la futura Gestión de Turnos (Sección 13)
    // ------------------------------------------------------------------
    public class PeluqueroDisponibleResumenVm
    {
        public int IdPeluquero { get; set; }
        public int IdUsuario { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string? FotoPerfil { get; set; }
        public bool TieneAgendaVigente { get; set; }
    }

    public class ResultadoDisponibilidadAgendaVm
    {
        public bool EstaDisponible { get; set; }
        public bool DisponibleLaboralmente { get; set; }
        public bool TieneConflictoTurno { get; set; }
        public int? IdAgendaAplicable { get; set; }
        public TimeOnly? HoraInicioEvaluada { get; set; }
        public TimeOnly? HoraFinEvaluada { get; set; }
        public string? MotivoNoDisponible { get; set; }
    }
}

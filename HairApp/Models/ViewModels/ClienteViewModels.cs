using System.ComponentModel.DataAnnotations;

namespace HairApp.Models.ViewModels
{
    public class ClienteFiltroDto
    {
        public string? Busqueda { get; set; }
        public string Estado { get; set; } = "todos";
        public string TipoAcceso { get; set; } = "todos";
        public string NivelIdentificacion { get; set; } = "todos";
        public string Orden { get; set; } = "nombre_asc";
        public int Pagina { get; set; } = 1;
        public int TamPagina { get; set; } = 10;

        public bool TieneFiltrosActivos =>
            !string.IsNullOrWhiteSpace(Busqueda)
            || !string.Equals(Estado, "todos", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(TipoAcceso, "todos", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(NivelIdentificacion, "todos", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(Orden, "nombre_asc", StringComparison.OrdinalIgnoreCase)
            || TamPagina != 10;
    }

    public class ClienteItemVm
    {
        public int IdCliente { get; set; }
        public int IdUsuario { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Apellido { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string? Dni { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public DateOnly? FechaNacimiento { get; set; }
        public string? FotoPerfil { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public bool TieneCuentaWeb { get; set; }
        public bool EsIdentificado { get; set; }
        public string TipoAccesoEtiqueta { get; set; } = string.Empty;
        public string NivelIdentificacionEtiqueta { get; set; } = string.Empty;
        public int CantidadTurnosConcluidos { get; set; }
        public int CantidadTurnosPendientes { get; set; }
        public DateTime? UltimaVisitaConcluida { get; set; }
    }

    public class ClienteListadoVm
    {
        public List<ClienteItemVm> Items { get; set; } = new();
        public ClienteFiltroDto Filtro { get; set; } = new();
        public int TotalRegistros { get; set; }
        public int TotalPaginas { get; set; }

        // KPIs generales del padrón completo de clientes (calculados dinámicamente)
        public int TotalClientes { get; set; }
        public int TotalActivos { get; set; }
        public int TotalInactivos { get; set; }
        public int TotalConCuentaWeb { get; set; }
        public int TotalPresenciales { get; set; }
        public int TotalSinIdentificacion { get; set; }
    }

    public class ClienteTelefonoCoincidenciaVm
    {
        public int IdCliente { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string? Dni { get; set; }
        public string? Telefono { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
    }

    public class ClienteCrearDto
    {
        [Required(ErrorMessage = "El nombre del cliente es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre no puede superar los 100 caracteres.")]
        [Display(Name = "Nombre")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El apellido del cliente es obligatorio.")]
        [StringLength(100, ErrorMessage = "El apellido no puede superar los 100 caracteres.")]
        [Display(Name = "Apellido")]
        public string Apellido { get; set; } = string.Empty;

        [StringLength(20, ErrorMessage = "El DNI no puede superar los 20 caracteres.")]
        [Display(Name = "DNI")]
        public string? Dni { get; set; }

        [StringLength(30, ErrorMessage = "El teléfono no puede superar los 30 caracteres.")]
        [Display(Name = "Teléfono")]
        public string? Telefono { get; set; }

        [StringLength(254, ErrorMessage = "El correo electrónico no puede superar los 254 caracteres.")]
        [Display(Name = "Correo electrónico de contacto")]
        public string? Email { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Fecha de nacimiento")]
        public DateOnly? FechaNacimiento { get; set; }

        public bool ConfirmarTelefonoCompartido { get; set; }
    }

    public class ClienteCrearPaginaVm
    {
        public ClienteCrearDto Formulario { get; set; } = new();
        public List<ClienteTelefonoCoincidenciaVm> CoincidenciasTelefono { get; set; } = new();
        public bool RequiereConfirmacionTelefono { get; set; }
    }

    public class ClienteEditarDto
    {
        [Range(1, int.MaxValue, ErrorMessage = "Identificador de cliente inválido.")]
        public int Id { get; set; }

        [Required(ErrorMessage = "El nombre del cliente es obligatorio.")]
        [StringLength(100, ErrorMessage = "El nombre no puede superar los 100 caracteres.")]
        [Display(Name = "Nombre")]
        public string Nombre { get; set; } = string.Empty;

        [Required(ErrorMessage = "El apellido del cliente es obligatorio.")]
        [StringLength(100, ErrorMessage = "El apellido no puede superar los 100 caracteres.")]
        [Display(Name = "Apellido")]
        public string Apellido { get; set; } = string.Empty;

        [StringLength(20, ErrorMessage = "El DNI no puede superar los 20 caracteres.")]
        [Display(Name = "DNI")]
        public string? Dni { get; set; }

        [StringLength(30, ErrorMessage = "El teléfono no puede superar los 30 caracteres.")]
        [Display(Name = "Teléfono")]
        public string? Telefono { get; set; }

        [StringLength(254, ErrorMessage = "El correo electrónico no puede superar los 254 caracteres.")]
        [Display(Name = "Correo electrónico")]
        public string? Email { get; set; }

        [DataType(DataType.Date)]
        [Display(Name = "Fecha de nacimiento")]
        public DateOnly? FechaNacimiento { get; set; }

        public bool ConfirmarTelefonoCompartido { get; set; }
    }

    public class ClienteEditarPaginaVm
    {
        public ClienteEditarDto Formulario { get; set; } = new();
        public bool TieneCuentaWeb { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public string? EmailCuentaWeb { get; set; }

        // Valores persistidos para comparar cambios antes de confirmar
        public string NombreOriginal { get; set; } = string.Empty;
        public string ApellidoOriginal { get; set; } = string.Empty;
        public string? DniOriginal { get; set; }
        public string? TelefonoOriginal { get; set; }
        public string? EmailOriginal { get; set; }
        public DateOnly? FechaNacimientoOriginal { get; set; }

        public List<ClienteTelefonoCoincidenciaVm> CoincidenciasTelefono { get; set; } = new();
        public bool RequiereConfirmacionTelefono { get; set; }
    }

    public class ClienteServicioHistorialVm
    {
        public int IdServicio { get; set; }
        public string NombreServicio { get; set; } = string.Empty;
        public string NombrePeluquero { get; set; } = string.Empty;
        public decimal PrecioAplicado { get; set; }
        public int DuracionMinutos { get; set; }
        public bool EsPrecioHistoricoVenta { get; set; }
    }

    public class ClienteTurnoHistorialItemVm
    {
        public int IdTurno { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public DateTime FechaHoraInicioLocal { get; set; }
        public DateTime FechaHoraFinLocal { get; set; }
        public string Estado { get; set; } = string.Empty;
        public bool EsConcluido { get; set; }
        public bool EsPendiente { get; set; }
        public bool EsCanceladoOAusente { get; set; }
        public bool EstaVencidoSinResolver { get; set; }
        public string? Observacion { get; set; }
        public string PeluquerosResumen { get; set; } = string.Empty;
        public List<ClienteServicioHistorialVm> ServiciosSolicitados { get; set; } = new();
        public List<ClienteServicioHistorialVm> ServiciosRealizados { get; set; } = new();
        public bool TieneVentaRegistrada { get; set; }
        public string? ComprobanteVenta { get; set; }
        public decimal SubtotalVenta { get; set; }
        public decimal DescuentoVenta { get; set; }
        public decimal MontoVentaHistorico { get; set; }
    }

    public class ClientePromocionResumenVm
    {
        public int IdClientePromocion { get; set; }
        public int IdPromocion { get; set; }
        public string NombrePromocion { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public string TipoDescuento { get; set; } = string.Empty;
        public decimal ValorDescuento { get; set; }
        public DateOnly FechaInicio { get; set; }
        public DateOnly FechaFin { get; set; }
        public string EstadoAsignacion { get; set; } = string.Empty;
        public string EstadoPromocion { get; set; } = string.Empty;
        public int AnioBeneficio { get; set; }
        public DateOnly FechaAsignacion { get; set; }
        public int? IdTurnoAplicado { get; set; }
    }

    public class ClienteTurnoBloqueanteVm
    {
        public int IdTurno { get; set; }
        public DateOnly Fecha { get; set; }
        public TimeOnly HoraInicio { get; set; }
        public TimeOnly HoraFin { get; set; }
        public string Estado { get; set; } = string.Empty;
        public bool EstaVencidoSinResolver { get; set; }
        public string ResumenServicios { get; set; } = string.Empty;
    }

    public class ClienteBajaResumenVm
    {
        public int IdCliente { get; set; }
        public string NombreCompleto { get; set; } = string.Empty;
        public string? Dni { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public bool TieneCuentaWeb { get; set; }
        public List<ClienteTurnoBloqueanteVm> TurnosPendientesBloqueantes { get; set; } = new();
        public bool PuedeDarseDeBaja =>
            string.Equals(Estado, EstadosRegistro.Activo, StringComparison.OrdinalIgnoreCase) &&
            TurnosPendientesBloqueantes.Count == 0;
    }

    public class ClienteDetalleVm
    {
        public int IdCliente { get; set; }
        public int IdUsuario { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Apellido { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string? Dni { get; set; }
        public string? Telefono { get; set; }
        public string? Email { get; set; }
        public DateOnly? FechaNacimiento { get; set; }
        public string? FotoPerfil { get; set; }
        public string Estado { get; set; } = EstadosRegistro.Activo;
        public bool TieneCuentaWeb { get; set; }
        public bool TieneBloqueoSeguridadActivo { get; set; }
        public string TipoAccesoEtiqueta { get; set; } = string.Empty;
        public string NivelIdentificacionEtiqueta { get; set; } = string.Empty;

        // KPIs calculados dinámicamente (sin columnas persistidas)
        public int TurnosConcluidos { get; set; }
        public int TurnosPendientes { get; set; }
        public DateTime? UltimaVisitaConcluida { get; set; }
        public decimal TotalVentasRegistradas { get; set; }
        public int PromocionesDisponibles { get; set; }

        // Historial paginado y filtrable
        public string EstadoTurnoFiltro { get; set; } = "todos";
        public int PaginaHistorial { get; set; } = 1;
        public int TamPaginaHistorial { get; set; } = 10;
        public int TotalTurnosCliente { get; set; }
        public int TotalTurnosFiltrados { get; set; }
        public int TotalPaginasHistorial { get; set; }
        public List<ClienteTurnoHistorialItemVm> HistorialTurnos { get; set; } = new();

        // Promociones asociadas (solo lectura)
        public List<ClientePromocionResumenVm> PromocionesAsociadas { get; set; } = new();

        // Turnos pendientes sin resolver que bloquean una eventual baja lógica
        public List<ClienteTurnoBloqueanteVm> TurnosPendientesBloqueantes { get; set; } = new();
    }
}

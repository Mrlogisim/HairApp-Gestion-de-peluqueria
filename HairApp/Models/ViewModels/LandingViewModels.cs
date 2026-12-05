namespace HairApp.Models.ViewModels
{
    public class LandingServicioVm
    {
        public int IdServicio { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Descripcion { get; set; } = string.Empty;
        public decimal Precio { get; set; }
        public int Duracion { get; set; }
    }

    public class LandingProfesionalVm
    {
        public int IdPeluquero { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Apellido { get; set; } = string.Empty;
        public string NombreCompleto { get; set; } = string.Empty;
        public string Iniciales { get; set; } = string.Empty;
        public string? Descripcion { get; set; }
        public string? FotoPerfil { get; set; }
        public List<string> ServiciosActivos { get; set; } = new();
    }

    public class LandingPromocionVm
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
        public string CondicionAplicacion { get; set; } = string.Empty;
    }

    public class LandingContactoVm
    {
        public string? Direccion { get; set; }
        public string? HorariosAtencion { get; set; }
        public string? TelefonoComercial { get; set; }
        public string? CorreoComercial { get; set; }
        public string? InstagramUrl { get; set; }
        public string? FacebookUrl { get; set; }
        public string? WhatsAppUrl { get; set; }

        public bool TieneRedesSociales =>
            !string.IsNullOrWhiteSpace(InstagramUrl) ||
            !string.IsNullOrWhiteSpace(FacebookUrl) ||
            !string.IsNullOrWhiteSpace(WhatsAppUrl);

        public bool TieneAlgunDato =>
            !string.IsNullOrWhiteSpace(Direccion) ||
            !string.IsNullOrWhiteSpace(HorariosAtencion) ||
            !string.IsNullOrWhiteSpace(TelefonoComercial) ||
            !string.IsNullOrWhiteSpace(CorreoComercial) ||
            TieneRedesSociales;
    }

    public class LandingUsuarioNavVm
    {
        public bool EstaAutenticado { get; set; }
        public string NombreMostrar { get; set; } = string.Empty;
        public string RolNombre { get; set; } = string.Empty;
        public bool EsPersonalAdministrativo { get; set; }
        public bool EsPeluquero { get; set; }
        public bool EsCliente { get; set; }
        public string? UrlDestinoPrincipal { get; set; }
        public string? TextoDestinoPrincipal { get; set; }
        public string? UrlReservarTurno { get; set; }
        public bool MostrarModalReservaInformativa { get; set; } = true;

        /// <summary>
        /// Punto de integración reservado para la futura redirección al portal de autogestión de clientes.
        /// Permanece en null hasta que dicho módulo exista.
        /// </summary>
        public string? UrlPortalClienteFuturo { get; set; }
    }

    public class LandingPaginaVm
    {
        public List<LandingServicioVm> Servicios { get; set; } = new();
        public List<LandingProfesionalVm> Profesionales { get; set; } = new();
        public List<LandingPromocionVm> Promociones { get; set; } = new();
        public LandingContactoVm Contacto { get; set; } = new();
        public LandingUsuarioNavVm Usuario { get; set; } = new();
        public bool HuboErrorCargaDatos { get; set; }
        public string? MensajeErrorCarga { get; set; }
        public string? MensajeInformativo { get; set; }
    }
}

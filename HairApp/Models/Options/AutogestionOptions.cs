namespace HairApp.Models.Options
{
    public class AutogestionClientesOptions
    {
        public const string SectionName = "AutogestionClientes";

        public int DiasRestablecimientoCuenta { get; set; } = 30;
        public int DiasParaResenarTurno { get; set; } = 30;
        public int LongitudMaximaComentarioResena { get; set; } = 500;
    }

    public class SmtpOptions
    {
        public const string SectionName = "Smtp";

        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 587;
        public bool EnableSsl { get; set; } = true;
        public string FromEmail { get; set; } = string.Empty;
        public string FromName { get; set; } = "HairApp";
        public string UserName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }
}

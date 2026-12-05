namespace HairApp.Services
{
    public sealed record EmailSendResult(
        bool Enviado,
        bool Configurado,
        string? MensajeError = null);

    public interface IEmailDeliveryService
    {
        bool EstaConfigurado { get; }
        Task<EmailSendResult> EnviarAsync(string emailDestino, string asunto, string cuerpoHtml);
    }
}

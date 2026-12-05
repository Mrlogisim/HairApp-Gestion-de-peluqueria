using System.Net;
using System.Net.Mail;
using HairApp.Models.Options;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.Extensions.Options;

namespace HairApp.Services
{
    /// <summary>
    /// Servicio SMTP configurable mediante appsettings / variables de entorno / User Secrets.
    /// Nunca simula envíos exitosos ni registra credenciales o tokens en los logs.
    /// </summary>
    public class SmtpEmailDeliveryService : IEmailDeliveryService, IEmailSender
    {
        private readonly SmtpOptions _options;
        private readonly ILogger<SmtpEmailDeliveryService> _logger;

        public SmtpEmailDeliveryService(
            IOptions<SmtpOptions> options,
            ILogger<SmtpEmailDeliveryService> logger)
        {
            _options = options.Value ?? new SmtpOptions();
            _logger = logger;
        }

        public bool EstaConfigurado =>
            !string.IsNullOrWhiteSpace(_options.Host) &&
            !string.IsNullOrWhiteSpace(_options.FromEmail) &&
            _options.Port > 0;

        public async Task<EmailSendResult> EnviarAsync(string emailDestino, string asunto, string cuerpoHtml)
        {
            if (string.IsNullOrWhiteSpace(emailDestino))
                return new EmailSendResult(false, EstaConfigurado, "La dirección de correo de destino es inválida.");

            if (!EstaConfigurado)
            {
                _logger.LogWarning("Envío de correo omitido: el proveedor SMTP no se encuentra configurado.");
                return new EmailSendResult(
                    false,
                    false,
                    "El servicio de correo electrónico SMTP no se encuentra configurado en el servidor.");
            }

            try
            {
                using var message = new MailMessage
                {
                    From = new MailAddress(_options.FromEmail.Trim(), string.IsNullOrWhiteSpace(_options.FromName) ? "HairApp" : _options.FromName.Trim()),
                    Subject = asunto,
                    Body = cuerpoHtml,
                    IsBodyHtml = true
                };
                message.To.Add(emailDestino.Trim());

                using var client = new SmtpClient(_options.Host.Trim(), _options.Port)
                {
                    EnableSsl = _options.EnableSsl,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false
                };

                if (!string.IsNullOrWhiteSpace(_options.UserName))
                {
                    client.Credentials = new NetworkCredential(_options.UserName.Trim(), _options.Password ?? string.Empty);
                }

                await client.SendMailAsync(message);
                return new EmailSendResult(true, true, null);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fallo al enviar correo electrónico mediante SMTP.");
                return new EmailSendResult(
                    false,
                    true,
                    "No se pudo enviar el correo electrónico mediante el servidor SMTP configurado.");
            }
        }

        public async Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            await EnviarAsync(email, subject, htmlMessage);
        }
    }
}

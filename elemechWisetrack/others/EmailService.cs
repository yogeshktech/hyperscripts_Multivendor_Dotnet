using System.Net;
using System.Net.Mail;

namespace elemechWisetrack.others
{
    public interface IEmailService
    {
        Task<bool> SendAsync(string to, string subject, string htmlBody);
    }

    public class EmailService : IEmailService
    {
        private readonly IConfiguration _configuration;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IConfiguration configuration, ILogger<EmailService> logger)
        {
            _configuration = configuration;
            _logger = logger;
        }

        public async Task<bool> SendAsync(string to, string subject, string htmlBody)
        {
            if (string.IsNullOrWhiteSpace(to)) return false;

            var host = Pick("Email:SmtpHost", "Email:Host", "SMTP_HOST", "MAIL_HOST");
            var portRaw = Pick("Email:SmtpPort", "Email:Port", "SMTP_PORT", "MAIL_PORT");
            var username = Pick("Email:Username", "Email:User", "SMTP_USER", "MAIL_USERNAME");
            var password = Pick("Email:Password", "SMTP_PASS", "MAIL_PASSWORD");
            var fromEmail = Pick("Email:FromEmail", "MAIL_FROM", "Email:Username", "SMTP_USER", "MAIL_USERNAME");
            var fromName = Pick("Email:FromName", "MAIL_FROM_NAME") ?? "Elemech";
            var enableSslRaw = Pick("Email:EnableSsl", "SMTP_SSL", "MAIL_SSL");

            if (string.IsNullOrWhiteSpace(host) ||
                string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(password) ||
                string.IsNullOrWhiteSpace(fromEmail))
            {
                _logger.LogWarning("Email settings are missing. Skip mail to {To}", to);
                return false;
            }

            if (!int.TryParse(portRaw, out var port)) port = 587;
            var enableSsl = !string.IsNullOrWhiteSpace(enableSslRaw) &&
                            bool.TryParse(enableSslRaw, out var sslFlag) &&
                            sslFlag;

            try
            {
                using var message = new MailMessage
                {
                    From = new MailAddress(fromEmail, fromName),
                    Subject = subject,
                    Body = htmlBody,
                    IsBodyHtml = true
                };
                message.To.Add(to);

                using var client = new SmtpClient(host, port)
                {
                    EnableSsl = enableSsl,
                    Credentials = new NetworkCredential(username, password)
                };

                await client.SendMailAsync(message);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send email to {To}", to);
                return false;
            }
        }

        private string? Pick(params string[] keys)
        {
            foreach (var key in keys)
            {
                var value = _configuration[key];
                if (!string.IsNullOrWhiteSpace(value))
                    return value.Trim();
            }
            return null;
        }
    }
}

using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using NotBook.Application.Auth;

namespace NotBook.Infrastructure.Email
{
    public interface IEmailSender
    {
        Task SendAsync(EmailMessage message, CancellationToken ct);
    }

    public class SmtpEmailSender : IEmailSender
    {
        private readonly EmailOptions _options;

        public SmtpEmailSender(IOptions<EmailOptions> options)
        {
            _options = options.Value;
        }

        public async Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            var mime = new MimeMessage();
            mime.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
            mime.To.Add(MailboxAddress.Parse(message.To));
            mime.Subject = message.Subject;
            mime.Body = new BodyBuilder { HtmlBody = message.HtmlBody, TextBody = message.TextBody }.ToMessageBody();

            using var client = new SmtpClient();
            // Only registered when Host is set (see ServiceRegistration).
            await client.ConnectAsync(
                _options.Host!, _options.Port,
                _options.UseStartTls ? SecureSocketOptions.StartTls : SecureSocketOptions.Auto, ct);

            if (!string.IsNullOrEmpty(_options.Username))
                await client.AuthenticateAsync(_options.Username, _options.Password ?? string.Empty, ct);

            await client.SendAsync(mime, ct);
            await client.DisconnectAsync(true, ct);
        }
    }

    // Development fallback: the link is what matters, so it goes to the log.
    public class LoggingEmailSender : IEmailSender
    {
        private readonly ILogger<LoggingEmailSender> _logger;

        public LoggingEmailSender(ILogger<LoggingEmailSender> logger)
        {
            _logger = logger;
        }

        public Task SendAsync(EmailMessage message, CancellationToken ct)
        {
            _logger.LogWarning(
                "SMTP not configured — email NOT sent. To: {To} | Subject: {Subject}\n{Body}",
                message.To, message.Subject, message.TextBody);
            return Task.CompletedTask;
        }
    }

    public class AppLinkBuilder : IAppLinkBuilder
    {
        private readonly string _baseUrl;

        public AppLinkBuilder(IOptions<AppOptions> options)
        {
            _baseUrl = options.Value.PublicUrl.TrimEnd('/');
        }

        public string EmailConfirmation(Guid userId, string token) =>
            $"{_baseUrl}/confirm-email?userId={userId}&token={Uri.EscapeDataString(token)}";

        public string PasswordReset(string email, string token) =>
            $"{_baseUrl}/reset-password?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";
    }
}

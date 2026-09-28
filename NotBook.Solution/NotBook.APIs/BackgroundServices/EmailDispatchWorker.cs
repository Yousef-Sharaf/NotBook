using NotBook.Infrastructure.Email;

namespace NotBook.APIs.BackgroundServices
{
    // Drains EmailQueue. Each message gets a few attempts with backoff so a brief SMTP
    // hiccup doesn't lose a password-reset link; persistent failure is logged and dropped
    // (the user can simply request another link).
    public class EmailDispatchWorker : BackgroundService
    {
        private static readonly TimeSpan[] RetryDelays = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

        private readonly EmailQueue _queue;
        private readonly IEmailSender _sender;
        private readonly ILogger<EmailDispatchWorker> _logger;

        public EmailDispatchWorker(EmailQueue queue, IEmailSender sender, ILogger<EmailDispatchWorker> logger)
        {
            _queue = queue;
            _sender = sender;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var message in _queue.Reader.ReadAllAsync(stoppingToken))
            {
                for (var attempt = 0; ; attempt++)
                {
                    try
                    {
                        await _sender.SendAsync(message, stoppingToken);
                        _logger.LogInformation("Sent email '{Subject}'", message.Subject);
                        break;
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception ex) when (attempt < RetryDelays.Length)
                    {
                        _logger.LogWarning(ex, "Email send failed (attempt {Attempt}); retrying", attempt + 1);
                        await Task.Delay(RetryDelays[attempt], stoppingToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Giving up on email '{Subject}' after {Attempts} attempts", message.Subject, attempt + 1);
                        break;
                    }
                }
            }
        }
    }
}

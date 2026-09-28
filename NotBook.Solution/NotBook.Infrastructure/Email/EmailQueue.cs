using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using NotBook.Application.Auth;

namespace NotBook.Infrastructure.Email
{
    // In-process queue drained by EmailDispatchWorker (APIs). Bounded so a flood of
    // forgot-password requests can't grow memory without limit; the rate limiter on
    // the auth endpoints keeps it well below the cap in practice. Queued mail is lost
    // on restart — acceptable for confirmation/reset links, which users can re-request.
    public class EmailQueue : IEmailQueue
    {
        private readonly Channel<EmailMessage> _channel =
            Channel.CreateBounded<EmailMessage>(new BoundedChannelOptions(1000)
            {
                FullMode = BoundedChannelFullMode.DropWrite
            });

        private readonly ILogger<EmailQueue> _logger;

        public EmailQueue(ILogger<EmailQueue> logger)
        {
            _logger = logger;
        }

        public ChannelReader<EmailMessage> Reader => _channel.Reader;

        public void Enqueue(EmailMessage message)
        {
            if (!_channel.Writer.TryWrite(message))
                _logger.LogError("Email queue is full; dropped message '{Subject}'", message.Subject);
        }
    }
}

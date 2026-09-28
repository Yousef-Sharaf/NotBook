using Microsoft.AspNetCore.SignalR;
using NotBook.Application.Exceptions;

namespace NotBook.APIs.Hubs
{
    // Maps Application exceptions to HubException, so a failed hub method rejects the
    // caller's invoke() promise instead of "succeeding" and sending a separate custom
    // "Error" event — the old test page had to log that as a special case.
    public class HubExceptionFilter : IHubFilter
    {
        private readonly ILogger<HubExceptionFilter> _logger;

        public HubExceptionFilter(ILogger<HubExceptionFilter> logger)
        {
            _logger = logger;
        }

        public async ValueTask<object?> InvokeMethodAsync(
            HubInvocationContext invocationContext, Func<HubInvocationContext, ValueTask<object?>> next)
        {
            try
            {
                return await next(invocationContext);
            }
            catch (AppException ex)
            {
                throw new HubException(ex.Message);
            }
            catch (Exception ex) when (ex is not HubException)
            {
                _logger.LogError(ex, "Unhandled exception in hub method {Method}", invocationContext.HubMethodName);
                throw new HubException("An unexpected error occurred.");
            }
        }
    }
}

using Microsoft.AspNetCore.SignalR;
using NotBook.Application.Presence;

namespace NotBook.APIs.Hubs
{
    public class SignalRPresenceNotifier : IPresenceNotifier
    {
        private readonly IHubContext<PresenceHub> _hubContext;

        public SignalRPresenceNotifier(IHubContext<PresenceHub> hubContext)
        {
            _hubContext = hubContext;
        }

        public Task CountsChangedAsync(PresenceCountsDto counts)
            => _hubContext.Clients.All.SendAsync("CountsUpdated", counts);
    }
}

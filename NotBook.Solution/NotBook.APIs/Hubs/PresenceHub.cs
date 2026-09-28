using Microsoft.AspNetCore.SignalR;
using NotBook.Application.Presence;
using NotBook.Application.Sessions;

namespace NotBook.APIs.Hubs
{
    // Deliberately anonymous: the global "how many people are around" counters are
    // meant to be visible to any visitor, logged in or not.
    public class PresenceHub : Hub
    {
        private readonly IPresenceTracker _tracker;
        private readonly ILiveSessionRegistry _registry;

        public PresenceHub(IPresenceTracker tracker, ILiveSessionRegistry registry)
        {
            _tracker = tracker;
            _registry = registry;
        }

        public override async Task OnConnectedAsync()
        {
            var visitorId = ParseVisitorId();
            if (visitorId == null)
            {
                Context.Abort();
                return;
            }

            _tracker.Connect(visitorId.Value, Context.ConnectionId);

            var counts = _tracker.GetCurrentCounts(_registry.CountUsersInSessions());
            await Clients.Caller.SendAsync("CountsUpdated", counts);

            await base.OnConnectedAsync();
        }

        public override Task OnDisconnectedAsync(Exception? exception)
        {
            _tracker.Disconnect(Context.ConnectionId);
            return base.OnDisconnectedAsync(exception);
        }

        private Guid? ParseVisitorId()
        {
            var raw = Context.GetHttpContext()?.Request.Query["visitorId"].ToString();
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }
}

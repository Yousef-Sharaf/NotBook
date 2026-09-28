using Microsoft.AspNetCore.SignalR;
using NotBook.Application.Sessions;

namespace NotBook.APIs.Hubs
{
    public class SignalRSessionNotifier : ISessionNotifier
    {
        private readonly IHubContext<SessionHub> _hubContext;

        public SignalRSessionNotifier(IHubContext<SessionHub> hubContext)
        {
            _hubContext = hubContext;
        }

        public Task SessionStateChangedAsync(SessionStateDto state)
            => _hubContext.Clients.Group(state.SessionId.ToString()).SendAsync("SessionState", state);

        public async Task ParticipantRemovedAsync(Guid sessionId, IReadOnlyCollection<string> connectionIds, RemovalReason reason)
        {
            var group = sessionId.ToString();
            var dto = new SessionRemovalDto(sessionId, reason);

            foreach (var connectionId in connectionIds)
                await _hubContext.Groups.RemoveFromGroupAsync(connectionId, group);

            await _hubContext.Clients.Clients(connectionIds.ToList()).SendAsync("RemovedFromSession", dto);
        }
    }
}

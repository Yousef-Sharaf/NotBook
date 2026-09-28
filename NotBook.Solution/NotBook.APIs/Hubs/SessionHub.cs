using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using NotBook.APIs.Auth;
using NotBook.Application.Exceptions;
using NotBook.Application.IServices;
using NotBook.Application.Sessions;

namespace NotBook.APIs.Hubs
{
    // Every method requires a valid JWT; the caller's identity always comes from the
    // token's sub claim, never from a parameter, closing the impersonation hole the
    // old (string joinCode, Guid userId) signature had.
    [Authorize]
    public class SessionHub : Hub
    {
        private readonly ILiveSessionRegistry _registry;
        private readonly ISessionService _sessionService;
        private readonly IAuthService _authService;

        public SessionHub(ILiveSessionRegistry registry, ISessionService sessionService, IAuthService authService)
        {
            _registry = registry;
            _sessionService = sessionService;
            _authService = authService;
        }

        public async Task<SessionStateDto> JoinSession(string joinCode)
        {
            var userId = Context.User!.GetUserId();
            // Also confirms the account still exists and refreshes LastSeen.
            var me = await _authService.GetMeAsync(userId);

            var session = await _sessionService.GetSessionByJoinCodeAsync(joinCode);
            if (session == null)
                throw new NotFoundException("Session not found");

            await Groups.AddToGroupAsync(Context.ConnectionId, session.Id.ToString());

            try
            {
                var info = new LiveSessionInfo(session.Id, session.JoinCode, session.Name, session.WorkDuration, session.BreakDuration);
                var identity = new ParticipantIdentity(userId, me.DisplayName);
                return await _registry.JoinAsync(info, identity, Context.ConnectionId);
            }
            catch
            {
                await Groups.RemoveFromGroupAsync(Context.ConnectionId, session.Id.ToString());
                throw;
            }
        }

        public Task LeaveSession() => _registry.LeaveAsync(Context.User!.GetUserId());

        public Task<SessionStateDto> StartTimer() => _registry.StartAsync(Context.User!.GetUserId());
        public Task<SessionStateDto> PauseTimer() => _registry.PauseAsync(Context.User!.GetUserId());
        public Task<SessionStateDto> SkipPhase() => _registry.SkipAsync(Context.User!.GetUserId());
        public Task<SessionStateDto> ResetTimer() => _registry.ResetAsync(Context.User!.GetUserId());

        public Task<SessionStateDto> UpdateDurations(int workMinutes, int breakMinutes) =>
            _registry.UpdateDurationsAsync(Context.User!.GetUserId(), workMinutes, breakMinutes);

        public Task KickParticipant(Guid userId) => _registry.KickAsync(Context.User!.GetUserId(), userId);

        public override async Task OnDisconnectedAsync(Exception? exception)
        {
            await _registry.DisconnectAsync(Context.ConnectionId);
            await base.OnDisconnectedAsync(exception);
        }
    }
}

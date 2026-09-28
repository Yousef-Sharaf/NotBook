using NotBook.Application.Sessions;

namespace NotBook.UnitTests.Fakes
{
    public class FakeSessionNotifier : ISessionNotifier
    {
        public List<SessionStateDto> StateChanges { get; } = new();
        public List<(Guid SessionId, IReadOnlyCollection<string> ConnectionIds, RemovalReason Reason)> Removals { get; } = new();

        public Task SessionStateChangedAsync(SessionStateDto state)
        {
            StateChanges.Add(state);
            return Task.CompletedTask;
        }

        public Task ParticipantRemovedAsync(Guid sessionId, IReadOnlyCollection<string> connectionIds, RemovalReason reason)
        {
            Removals.Add((sessionId, connectionIds, reason));
            return Task.CompletedTask;
        }
    }
}

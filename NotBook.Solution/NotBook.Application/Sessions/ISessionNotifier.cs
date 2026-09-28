namespace NotBook.Application.Sessions
{
    public interface ISessionNotifier
    {
        // Sent to the whole session group whenever anything in the snapshot changes.
        Task SessionStateChangedAsync(SessionStateDto state);

        // Sent only to the removed participant's own connections, which are also
        // removed from the SignalR group so they stop receiving future state updates.
        Task ParticipantRemovedAsync(Guid sessionId, IReadOnlyCollection<string> connectionIds, RemovalReason reason);
    }
}

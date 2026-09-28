using NotBook.Domain.Entities;

namespace NotBook.Application.Sessions
{
    // The registry is a process-lifetime singleton; AppDbContext is scoped. This port
    // lets the registry persist side effects without holding a DbContext of its own.
    public interface ILiveSessionStore
    {
        Task MarkEndedAsync(Guid sessionId, DateTime endedAtUtc);
        Task SaveDurationsAsync(Guid sessionId, int workMinutes, int breakMinutes, Guid updatedByUserId);
        Task AddFocusRecordsAsync(IReadOnlyList<FocusRecord> records);
    }
}

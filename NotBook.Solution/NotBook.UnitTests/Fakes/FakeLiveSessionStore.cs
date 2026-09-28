using NotBook.Application.Sessions;
using NotBook.Domain.Entities;

namespace NotBook.UnitTests.Fakes
{
    public class FakeLiveSessionStore : ILiveSessionStore
    {
        public List<(Guid SessionId, DateTime EndedAtUtc)> EndedCalls { get; } = new();
        public List<(Guid SessionId, int WorkMinutes, int BreakMinutes, Guid UpdatedByUserId)> DurationSaves { get; } = new();
        public List<FocusRecord> FocusRecords { get; } = new();

        public Task MarkEndedAsync(Guid sessionId, DateTime endedAtUtc)
        {
            EndedCalls.Add((sessionId, endedAtUtc));
            return Task.CompletedTask;
        }

        public Task SaveDurationsAsync(Guid sessionId, int workMinutes, int breakMinutes, Guid updatedByUserId)
        {
            DurationSaves.Add((sessionId, workMinutes, breakMinutes, updatedByUserId));
            return Task.CompletedTask;
        }

        public Task AddFocusRecordsAsync(IReadOnlyList<FocusRecord> records)
        {
            FocusRecords.AddRange(records);
            return Task.CompletedTask;
        }
    }
}

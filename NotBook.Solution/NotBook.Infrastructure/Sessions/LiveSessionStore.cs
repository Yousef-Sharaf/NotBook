using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NotBook.Application.Sessions;
using NotBook.Domain.Entities;
using NotBook.Infrastructure.Data;

namespace NotBook.Infrastructure.Sessions
{
    public class LiveSessionStore : ILiveSessionStore
    {
        private readonly IServiceScopeFactory _scopeFactory;

        public LiveSessionStore(IServiceScopeFactory scopeFactory)
        {
            _scopeFactory = scopeFactory;
        }

        public async Task MarkEndedAsync(Guid sessionId, DateTime endedAtUtc)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await db.Sessions
                .Where(s => s.Id == sessionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.EndedAtUtc, endedAtUtc)
                    .SetProperty(x => x.UpdatedAt, DateTime.UtcNow)); // bulk update: the audit interceptor doesn't see it
        }

        public async Task SaveDurationsAsync(Guid sessionId, int workMinutes, int breakMinutes, Guid updatedByUserId)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            await db.Sessions
                .Where(s => s.Id == sessionId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.WorkDuration, workMinutes)
                    .SetProperty(x => x.BreakDuration, breakMinutes)
                    .SetProperty(x => x.UpdatedByUserId, updatedByUserId)
                    .SetProperty(x => x.UpdatedAt, DateTime.UtcNow));
        }

        public async Task AddFocusRecordsAsync(IReadOnlyList<FocusRecord> records)
        {
            if (records.Count == 0)
                return;

            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            db.FocusRecords.AddRange(records);
            await db.SaveChangesAsync();
        }
    }
}

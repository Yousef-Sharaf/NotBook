using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NotBook.Application.DTOs;
using NotBook.Application.IServices;
using NotBook.Application.Sessions;
using NotBook.Domain.Entities;
using NotBook.Domain.Timers;
using NotBook.Infrastructure.Data;
using NotBook.IntegrationTests.Infrastructure;

namespace NotBook.IntegrationTests.Stats
{
    public class StatsAndCleanupTests : IClassFixture<NotBookApiFactory>, IAsyncLifetime
    {
        private readonly NotBookApiFactory _factory;
        private readonly List<HubConnection> _connections = new();

        public StatsAndCleanupTests(NotBookApiFactory factory) => _factory = factory;

        public Task InitializeAsync() => Task.CompletedTask;

        public async Task DisposeAsync()
        {
            foreach (var connection in _connections)
                await connection.DisposeAsync();
        }

        private async Task<HubConnection> ConnectAsync(string token)
        {
            var connection = await _factory.ConnectSessionHubAsync(token);
            _connections.Add(connection);
            return connection;
        }

        private static HttpRequestMessage AuthedGet(string url, string token)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return request;
        }

        [Fact]
        public async Task CompletedWorkPhase_RecordsStats_VisibleToAccount_HiddenFromGuest()
        {
            var httpClient = _factory.CreateClient();
            var host = await httpClient.DevLoginAsync("StatsHost-" + Guid.NewGuid().ToString("N")[..8]);
            var guest = await httpClient.GuestLoginAsync("StatsGuest-" + Guid.NewGuid().ToString("N")[..8]);

            var createResponse = await httpClient.CreateSessionAsync(host.Token);
            createResponse.EnsureSuccessStatusCode();
            var session = (await createResponse.Content.ReadFromJsonAsync<SessionResultDto>())!;

            var hostConn = await ConnectAsync(host.Token);
            await hostConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            var guestConn = await ConnectAsync(guest.Token);
            var guestEvents = new HubEventRecorder(guestConn);
            await guestConn.InvokeAsync<SessionStateDto>("JoinSession", session.JoinCode);

            await hostConn.InvokeAsync<SessionStateDto>("StartTimer");
            _factory.Clock.Advance(TimeSpan.FromMinutes(25) + TimeSpan.FromSeconds(1));

            await guestEvents.WaitForStateAsync(s => s.Timer.Phase == TimerPhase.Break, TimeSpan.FromSeconds(10));

            var hostStatsResponse = await httpClient.SendAsync(AuthedGet("/api/stats/me", host.Token));
            hostStatsResponse.EnsureSuccessStatusCode();
            var hostStats = await hostStatsResponse.Content.ReadFromJsonAsync<StatsDto>();
            Assert.Equal(1, hostStats!.CompletedWorkPhases);
            Assert.Equal(25, hostStats.TotalFocusMinutes);

            var guestStatsResponse = await httpClient.SendAsync(AuthedGet("/api/stats/me", guest.Token));
            Assert.Equal(HttpStatusCode.Forbidden, guestStatsResponse.StatusCode);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var recordCount = await db.FocusRecords.CountAsync(r => r.SessionId == session.Id);
            Assert.Equal(2, recordCount); // host and guest were both connected when Work completed
        }

        [Fact]
        public async Task GuestCleanup_DeletesOnlyStaleUnusedGuests()
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = _factory.Clock.GetUtcNow().UtcDateTime;

            var staleGuest = new User { Username = "StaleGuest", IsGuest = true, LastSeenAtUtc = now.AddDays(-31) };
            var freshGuest = new User { Username = "FreshGuest", IsGuest = true, LastSeenAtUtc = now.AddDays(-1) };
            var accountOwner = new User
            {
                Username = "Owner",
                IsGuest = false,
                GoogleSubject = "dev|cleanup-owner-" + Guid.NewGuid().ToString("N")[..8]
            };
            db.Users.AddRange(staleGuest, freshGuest, accountOwner);
            await db.SaveChangesAsync();

            // The stale guest needs a real session to point a FocusRecord at (the
            // SessionId FK is Restrict).
            var throwawaySession = new Session
            {
                JoinCode = "CLN" + Guid.NewGuid().ToString("N")[..3].ToUpperInvariant(),
                WorkDuration = 25,
                BreakDuration = 5,
                CreatedByUserId = accountOwner.Id,
                UpdatedByUserId = accountOwner.Id
            };
            db.Sessions.Add(throwawaySession);
            await db.SaveChangesAsync();

            db.FocusRecords.Add(new FocusRecord
            {
                UserId = staleGuest.Id,
                SessionId = throwawaySession.Id,
                WorkMinutes = 25,
                CompletedAtUtc = now.AddDays(-31)
            });
            await db.SaveChangesAsync();

            var cleanup = scope.ServiceProvider.GetRequiredService<IGuestCleanupService>();
            var deletedCount = await cleanup.CleanupAsync(CancellationToken.None);

            Assert.Equal(1, deletedCount);
            Assert.False(await db.Users.AnyAsync(u => u.Id == staleGuest.Id));
            Assert.False(await db.FocusRecords.AnyAsync(r => r.UserId == staleGuest.Id));
            Assert.True(await db.Users.AnyAsync(u => u.Id == freshGuest.Id));
        }
    }
}

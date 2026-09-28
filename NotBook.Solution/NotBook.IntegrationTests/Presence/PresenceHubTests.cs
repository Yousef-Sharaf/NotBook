using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;
using NotBook.Application.Presence;
using NotBook.IntegrationTests.Infrastructure;

namespace NotBook.IntegrationTests.Presence
{
    public class PresenceHubTests : IClassFixture<NotBookApiFactory>
    {
        private readonly NotBookApiFactory _factory;

        public PresenceHubTests(NotBookApiFactory factory) => _factory = factory;

        [Fact]
        public async Task Connect_TwoVisitors_OneWithTwoTabs_OnlineCountIsTwo()
        {
            var visitorA = Guid.NewGuid();
            var visitorB = Guid.NewGuid();

            await using var connA1 = await _factory.ConnectPresenceHubAsync(visitorA);
            await using var connA2 = await _factory.ConnectPresenceHubAsync(visitorA); // second tab, same visitor
            await using var connB = await _factory.ConnectPresenceHubAsync(visitorB);

            var received = Channel.CreateUnbounded<PresenceCountsDto>();
            connB.On<PresenceCountsDto>("CountsUpdated", counts => received.Writer.TryWrite(counts));

            // StartAsync() resolves when the handshake completes, which can be before
            // the server's OnConnectedAsync has registered that visitor. So a single tick
            // may legitimately broadcast a lower count; keep ticking (past the 5s
            // throttle each time) until the expected count arrives.
            for (var attempt = 0; attempt < 10; attempt++)
            {
                _factory.Clock.Advance(TimeSpan.FromSeconds(6));

                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                try
                {
                    while (true)
                    {
                        var counts = await received.Reader.ReadAsync(cts.Token);
                        if (counts.Online == 2)
                            return;
                    }
                }
                catch (OperationCanceledException)
                {
                    // no matching broadcast this round; tick again
                }
            }

            Assert.Fail("Never received CountsUpdated with Online == 2.");
        }
    }
}

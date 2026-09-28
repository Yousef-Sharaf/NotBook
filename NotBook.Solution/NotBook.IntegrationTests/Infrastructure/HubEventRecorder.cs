using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR.Client;
using NotBook.Application.Sessions;

namespace NotBook.IntegrationTests.Infrastructure
{
    // Records every SessionState/RemovedFromSession event a connection receives, and
    // lets a test wait for one matching a predicate — no Task.Delay guessing games.
    public class HubEventRecorder
    {
        private readonly Channel<SessionStateDto> _states = Channel.CreateUnbounded<SessionStateDto>();
        private readonly Channel<SessionRemovalDto> _removals = Channel.CreateUnbounded<SessionRemovalDto>();

        private readonly List<SessionStateDto> _receivedStates = new();
        private readonly List<SessionRemovalDto> _receivedRemovals = new();

        public HubEventRecorder(HubConnection connection)
        {
            connection.On<SessionStateDto>("SessionState", state =>
            {
                lock (_receivedStates) _receivedStates.Add(state);
                _states.Writer.TryWrite(state);
            });

            connection.On<SessionRemovalDto>("RemovedFromSession", removal =>
            {
                lock (_receivedRemovals) _receivedRemovals.Add(removal);
                _removals.Writer.TryWrite(removal);
            });
        }

        public async Task<SessionStateDto> WaitForStateAsync(Func<SessionStateDto, bool> predicate, TimeSpan? timeout = null)
        {
            lock (_receivedStates)
            {
                var already = _receivedStates.LastOrDefault(predicate);
                if (already != null) return already;
            }

            using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(5));
            try
            {
                await foreach (var state in _states.Reader.ReadAllAsync(cts.Token))
                {
                    if (predicate(state)) return state;
                }
            }
            catch (OperationCanceledException)
            {
                // falls through to the exception below with a clearer message
            }

            throw new TimeoutException("Timed out waiting for a matching SessionState.");
        }

        public async Task<SessionRemovalDto> WaitForRemovalAsync(Func<SessionRemovalDto, bool> predicate, TimeSpan? timeout = null)
        {
            lock (_receivedRemovals)
            {
                var already = _receivedRemovals.LastOrDefault(predicate);
                if (already != null) return already;
            }

            using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromSeconds(5));
            try
            {
                await foreach (var removal in _removals.Reader.ReadAllAsync(cts.Token))
                {
                    if (predicate(removal)) return removal;
                }
            }
            catch (OperationCanceledException)
            {
                // falls through to the exception below with a clearer message
            }

            throw new TimeoutException("Timed out waiting for a matching RemovedFromSession.");
        }
    }
}

using NotBook.Domain.Sessions;
using NotBook.Domain.Timers;

namespace NotBook.Application.Sessions
{
    internal sealed class LiveSession
    {
        public required Guid SessionId { get; init; }
        public required string JoinCode { get; init; }
        public string? Name { get; set; }
        public required SessionDurations Durations { get; set; }
        public required SessionTimer Timer { get; set; }
        public Guid HostUserId { get; set; }
        public long Version { get; set; }
        public Dictionary<Guid, LiveParticipant> Participants { get; } = new();
    }
}

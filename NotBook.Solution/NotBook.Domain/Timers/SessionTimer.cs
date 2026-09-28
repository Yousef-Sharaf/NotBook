using NotBook.Domain.Sessions;

namespace NotBook.Domain.Timers
{
    // A phase that finished naturally while the timer was running. Domain-level and
    // deliberately minimal — the registry (in Application) is what knows which
    // session/users this belongs to, for M5's focus-record bookkeeping.
    public sealed record CompletedPhase(TimerPhase Phase, TimeSpan Duration, DateTimeOffset EndedAtUtc);

    // Pure phase math: given durations, "now", and the timer's own state, what phase
    // are we in and how much time is left. No I/O, no session/user knowledge — every
    // transition below is a value, so testing it never needs a running clock or a
    // background service, just a "now" to pass in.
    public sealed record SessionTimer
    {
        public required TimerPhase Phase { get; init; }
        public required bool IsRunning { get; init; }
        public required TimeSpan PhaseDuration { get; init; }
        public DateTimeOffset? PhaseEndsAtUtc { get; init; } // set only while running
        public required TimeSpan RemainingWhenPaused { get; init; } // set only while paused

        public static SessionTimer Initial(SessionDurations durations)
        {
            var workDuration = TimeSpan.FromMinutes(durations.WorkMinutes);
            return new SessionTimer
            {
                Phase = TimerPhase.Work,
                IsRunning = false,
                PhaseDuration = workDuration,
                PhaseEndsAtUtc = null,
                RemainingWhenPaused = workDuration
            };
        }

        // "Pristine" = paused with the full phase duration still remaining — nothing
        // has actually run yet (fresh, or just Reset/Skip'd while paused). This is what
        // lets a duration edit before Start take effect immediately instead of waiting
        // for a "next phase" that hasn't begun.
        public bool IsPristine => !IsRunning && RemainingWhenPaused == PhaseDuration;

        public SessionTimer Start(DateTimeOffset now)
        {
            if (IsRunning)
                return this;

            return this with { IsRunning = true, PhaseEndsAtUtc = now + RemainingWhenPaused };
        }

        public SessionTimer Pause(DateTimeOffset now)
        {
            if (!IsRunning)
                return this;

            var remaining = PhaseEndsAtUtc!.Value - now;
            if (remaining < TimeSpan.Zero)
                remaining = TimeSpan.Zero;

            return this with { IsRunning = false, PhaseEndsAtUtc = null, RemainingWhenPaused = remaining };
        }

        // Jumps straight to the other phase at its full duration, keeping whatever
        // running/paused state the timer was already in.
        public SessionTimer Skip(DateTimeOffset now, SessionDurations durations)
        {
            var nextPhase = Phase == TimerPhase.Work ? TimerPhase.Break : TimerPhase.Work;
            var nextDuration = PhaseDurationFor(nextPhase, durations);

            return this with
            {
                Phase = nextPhase,
                PhaseDuration = nextDuration,
                PhaseEndsAtUtc = IsRunning ? now + nextDuration : null,
                RemainingWhenPaused = nextDuration
            };
        }

        public SessionTimer Reset(SessionDurations durations) => Initial(durations);

        // Applies from the next phase by default — the phase already in progress keeps
        // its original length. Exception: a pristine timer has no "in progress" phase
        // to protect, so the new value shows immediately.
        public SessionTimer ApplyDurations(SessionDurations durations)
        {
            if (!IsPristine)
                return this;

            var duration = PhaseDurationFor(Phase, durations);
            return this with { PhaseDuration = duration, RemainingWhenPaused = duration };
        }

        public TimeSpan GetRemaining(DateTimeOffset now)
        {
            if (!IsRunning)
                return RemainingWhenPaused;

            var remaining = PhaseEndsAtUtc!.Value - now;
            return remaining < TimeSpan.Zero ? TimeSpan.Zero : remaining;
        }

        // Flips through every phase boundary "now" has passed, each new phase starting
        // exactly when the previous one ended (never drifting behind a wall clock even
        // if a tick was late or many phases were skipped, e.g. under a fast-forwarded
        // test clock). A zero-length Break flips through in the same loop; it always
        // terminates because Work is at least 25 minutes.
        public (SessionTimer Next, IReadOnlyList<CompletedPhase> Completed) Advance(DateTimeOffset now, SessionDurations durations)
        {
            if (!IsRunning)
                return (this, Array.Empty<CompletedPhase>());

            List<CompletedPhase>? completed = null;
            var current = this;

            while (current.IsRunning && current.PhaseEndsAtUtc!.Value <= now)
            {
                var endedAt = current.PhaseEndsAtUtc.Value;
                (completed ??= new()).Add(new CompletedPhase(current.Phase, current.PhaseDuration, endedAt));

                var nextPhase = current.Phase == TimerPhase.Work ? TimerPhase.Break : TimerPhase.Work;
                var nextDuration = PhaseDurationFor(nextPhase, durations);

                current = current with
                {
                    Phase = nextPhase,
                    PhaseDuration = nextDuration,
                    PhaseEndsAtUtc = endedAt + nextDuration,
                    RemainingWhenPaused = nextDuration
                };
            }

            return (current, (IReadOnlyList<CompletedPhase>?)completed ?? Array.Empty<CompletedPhase>());
        }

        private static TimeSpan PhaseDurationFor(TimerPhase phase, SessionDurations durations) =>
            TimeSpan.FromMinutes(phase == TimerPhase.Work ? durations.WorkMinutes : durations.BreakMinutes);
    }
}

using NotBook.Domain.Sessions;
using NotBook.Domain.Timers;

namespace NotBook.UnitTests.Domain
{
    public class SessionTimerTests
    {
        private static readonly SessionDurations Durations = new(25, 5);
        private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        [Fact]
        public void Initial_IsPausedAtFullWorkDuration()
        {
            var timer = SessionTimer.Initial(Durations);

            Assert.Equal(TimerPhase.Work, timer.Phase);
            Assert.False(timer.IsRunning);
            Assert.Equal(TimeSpan.FromMinutes(25), timer.RemainingWhenPaused);
            Assert.True(timer.IsPristine);
        }

        [Fact]
        public void Start_SetsPhaseEndsAt_NowPlusRemaining()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);

            Assert.True(timer.IsRunning);
            Assert.Equal(Start + TimeSpan.FromMinutes(25), timer.PhaseEndsAtUtc);
        }

        [Fact]
        public void Start_WhenAlreadyRunning_IsNoOp()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            var startedAgain = timer.Start(Start.AddMinutes(5));

            Assert.Equal(timer.PhaseEndsAtUtc, startedAgain.PhaseEndsAtUtc);
        }

        [Fact]
        public void Pause_CapturesRemainingTime()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            var paused = timer.Pause(Start.AddMinutes(10));

            Assert.False(paused.IsRunning);
            Assert.Equal(TimeSpan.FromMinutes(15), paused.RemainingWhenPaused);
        }

        [Fact]
        public void Pause_PastPhaseEnd_ClampsAtZero()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            var paused = timer.Pause(Start.AddMinutes(30)); // 5 min past the 25-min phase

            Assert.Equal(TimeSpan.Zero, paused.RemainingWhenPaused);
        }

        [Fact]
        public void Pause_WhenAlreadyPaused_IsNoOp()
        {
            var timer = SessionTimer.Initial(Durations);
            var paused = timer.Pause(Start.AddMinutes(5));

            Assert.Equal(timer, paused);
        }

        [Fact]
        public void Resume_AfterPause_ContinuesFromRemaining()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start).Pause(Start.AddMinutes(10));
            var resumed = timer.Start(Start.AddMinutes(20)); // resumed 10 min later

            Assert.Equal(Start.AddMinutes(20) + TimeSpan.FromMinutes(15), resumed.PhaseEndsAtUtc);
        }

        [Fact]
        public void Skip_WhileRunning_MovesToOtherPhaseAtFullDuration_StaysRunning()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            var skipped = timer.Skip(Start.AddMinutes(3), Durations);

            Assert.Equal(TimerPhase.Break, skipped.Phase);
            Assert.True(skipped.IsRunning);
            Assert.Equal(Start.AddMinutes(3) + TimeSpan.FromMinutes(5), skipped.PhaseEndsAtUtc);
        }

        [Fact]
        public void Skip_WhilePaused_MovesToOtherPhase_StaysPaused_BecomesPristine()
        {
            var timer = SessionTimer.Initial(Durations);
            var skipped = timer.Skip(Start, Durations);

            Assert.Equal(TimerPhase.Break, skipped.Phase);
            Assert.False(skipped.IsRunning);
            Assert.Equal(TimeSpan.FromMinutes(5), skipped.RemainingWhenPaused);
            Assert.True(skipped.IsPristine);
        }

        [Fact]
        public void Reset_ReturnsToInitialWorkState()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start).Skip(Start, Durations);
            var reset = timer.Reset(Durations);

            Assert.Equal(TimerPhase.Work, reset.Phase);
            Assert.False(reset.IsRunning);
            Assert.Equal(TimeSpan.FromMinutes(25), reset.RemainingWhenPaused);
        }

        [Fact]
        public void ApplyDurations_WhenPristine_TakesEffectImmediately()
        {
            var timer = SessionTimer.Initial(Durations);
            var updated = timer.ApplyDurations(new SessionDurations(50, 10));

            Assert.Equal(TimeSpan.FromMinutes(50), updated.PhaseDuration);
            Assert.Equal(TimeSpan.FromMinutes(50), updated.RemainingWhenPaused);
        }

        [Fact]
        public void ApplyDurations_WhenNotPristine_LeavesCurrentPhaseUnchanged()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            var updated = timer.ApplyDurations(new SessionDurations(50, 10));

            Assert.Equal(TimeSpan.FromMinutes(25), updated.PhaseDuration); // unchanged
            Assert.Equal(timer.PhaseEndsAtUtc, updated.PhaseEndsAtUtc);
        }

        [Fact]
        public void Advance_BeforePhaseEnds_NoChange_NoCompletions()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            var (next, completed) = timer.Advance(Start.AddMinutes(10), Durations);

            Assert.Empty(completed);
            Assert.Equal(timer.PhaseEndsAtUtc, next.PhaseEndsAtUtc);
        }

        [Fact]
        public void Advance_PastPhaseEnd_FlipsOnceToBreak()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            var (next, completed) = timer.Advance(Start.AddMinutes(26), Durations);

            Assert.Single(completed);
            Assert.Equal(TimerPhase.Work, completed[0].Phase);
            Assert.Equal(TimerPhase.Break, next.Phase);
            Assert.True(next.IsRunning);
        }

        [Fact]
        public void Advance_NoDrift_NextPhaseStartsExactlyAtPreviousEnd()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            var (next, _) = timer.Advance(Start.AddMinutes(26), Durations); // ticked 1 min late

            var expectedEnd = Start + TimeSpan.FromMinutes(25) + TimeSpan.FromMinutes(5);
            Assert.Equal(expectedEnd, next.PhaseEndsAtUtc);
        }

        [Fact]
        public void Advance_FarPastMultiplePhaseEnds_FlipsThroughAllOfThem()
        {
            var timer = SessionTimer.Initial(Durations).Start(Start);
            // Work(25) + Break(5) + Work(25) = 55 min for two full cycles; go a bit past.
            var (next, completed) = timer.Advance(Start.AddMinutes(56), Durations);

            Assert.Equal(3, completed.Count); // Work, Break, Work
            Assert.Equal(TimerPhase.Break, next.Phase);
        }

        [Fact]
        public void Advance_ZeroLengthBreak_FlipsThroughInSameTick()
        {
            var zeroBreak = new SessionDurations(25, 0);
            var timer = SessionTimer.Initial(zeroBreak).Start(Start);

            var (next, completed) = timer.Advance(Start.AddMinutes(25), zeroBreak);

            Assert.Equal(2, completed.Count); // Work completes, the 0-length Break completes right after
            Assert.Equal(TimerPhase.Work, next.Phase); // back around to Work
            Assert.True(next.IsRunning);
        }

        [Fact]
        public void Advance_WhilePaused_ReturnsSameInstance_NoCompletions()
        {
            var timer = SessionTimer.Initial(Durations);
            var (next, completed) = timer.Advance(Start.AddMinutes(100), Durations);

            Assert.Empty(completed);
            Assert.Equal(timer, next);
        }
    }
}

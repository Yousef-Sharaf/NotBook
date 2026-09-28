using NotBook.Domain.Sessions;

namespace NotBook.UnitTests.Domain
{
    public class SessionDurationsTests
    {
        [Theory]
        [InlineData(24, false)]
        [InlineData(25, true)]
        [InlineData(480, true)]
        [InlineData(481, false)]
        public void WorkDuration_Boundaries(int workMinutes, bool expectedValid)
        {
            var ok = SessionDurations.TryCreate(workMinutes, 0, out _, out _);
            Assert.Equal(expectedValid, ok);
        }

        [Fact]
        public void BreakDuration_Zero_IsValid()
        {
            Assert.True(SessionDurations.TryCreate(25, 0, out _, out _));
        }

        [Theory]
        [InlineData(90, true)]
        [InlineData(91, false)]
        public void BreakDuration_UpperBoundary(int breakMinutes, bool expectedValid)
        {
            // Work = 480, so 20% of work (= 96) never blocks the 90/91 boundary under test.
            var ok = SessionDurations.TryCreate(480, breakMinutes, out _, out _);
            Assert.Equal(expectedValid, ok);
        }

        [Fact]
        public void BreakDuration_MoreThan20PercentOfWork_Invalid()
        {
            // 25 / 5 = 5 exactly (allowed); 6 exceeds 20%.
            Assert.True(SessionDurations.TryCreate(25, 5, out _, out _));

            Assert.False(SessionDurations.TryCreate(25, 6, out _, out var error));
            Assert.Contains("20%", error);
        }

        [Fact]
        public void TryCreate_Valid_ReturnsPopulatedRecord()
        {
            var ok = SessionDurations.TryCreate(25, 5, out var durations, out var error);

            Assert.True(ok);
            Assert.Null(error);
            Assert.Equal(25, durations!.WorkMinutes);
            Assert.Equal(5, durations.BreakMinutes);
        }
    }
}

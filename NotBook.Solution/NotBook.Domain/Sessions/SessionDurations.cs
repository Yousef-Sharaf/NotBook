namespace NotBook.Domain.Sessions
{
    // The single source of the Work/Break duration rules. DTOs keep [Range] attributes
    // for quick model-validation error messages, but the 20%-ratio rule (which spans
    // both fields) only lives here.
    public sealed record SessionDurations(int WorkMinutes, int BreakMinutes)
    {
        public static bool TryCreate(int workMinutes, int breakMinutes, out SessionDurations? durations, out string? error)
        {
            if (workMinutes < 25 || workMinutes > 480)
            {
                durations = null;
                error = "Work duration must be between 25 and 480 minutes.";
                return false;
            }

            if (breakMinutes < 0 || breakMinutes > 90)
            {
                durations = null;
                error = "Break duration must be 90 minutes or less.";
                return false;
            }

            if (breakMinutes > workMinutes / 5)
            {
                durations = null;
                error = "Break duration must be 20% or less of work duration.";
                return false;
            }

            durations = new SessionDurations(workMinutes, breakMinutes);
            error = null;
            return true;
        }
    }
}

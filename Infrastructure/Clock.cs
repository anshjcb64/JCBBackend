namespace AshPro.Api.Infrastructure
{
    /// <summary>
    /// Business-date helpers over the injected <see cref="TimeProvider"/>, so services never read the system
    /// clock directly and tests can supply a fixed time.
    /// </summary>
    public static class ClockExtensions
    {
        public static DateTime UtcNow(this TimeProvider clock) => clock.GetUtcNow().UtcDateTime;

        public static DateOnly Today(this TimeProvider clock) => DateOnly.FromDateTime(clock.UtcNow());
    }
}

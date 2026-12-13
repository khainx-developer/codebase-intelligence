namespace CodebaseIntelligence.Ingestion;

internal static class RetryBackoff
{
    public static TimeSpan DelayFor(int attempts, TimeSpan baseDelay, TimeSpan maxDelay)
    {
        if (attempts < 1)
        {
            attempts = 1;
        }

        var exponent = Math.Min(attempts - 1, 30);
        var multiplier = 1L << exponent;
        var baseTicks = baseDelay.Ticks;

        long scaledTicks;
        if (multiplier > long.MaxValue / Math.Max(baseTicks, 1))
        {
            scaledTicks = maxDelay.Ticks;
        }
        else
        {
            scaledTicks = baseTicks * multiplier;
            if (scaledTicks > maxDelay.Ticks)
            {
                scaledTicks = maxDelay.Ticks;
            }
        }

        return TimeSpan.FromTicks(scaledTicks);
    }
}

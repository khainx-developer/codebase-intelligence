using CodebaseIntelligence.Ingestion;

namespace CodebaseIntelligence.UnitTests;

public sealed class RetryBackoffTests
{
    [Fact]
    public void Delay_follows_exponential_backoff_with_cap()
    {
        var baseDelay = TimeSpan.FromSeconds(2);
        var maxDelay = TimeSpan.FromSeconds(10);

        Assert.Equal(TimeSpan.FromSeconds(2), RetryBackoff.DelayFor(1, baseDelay, maxDelay));
        Assert.Equal(TimeSpan.FromSeconds(4), RetryBackoff.DelayFor(2, baseDelay, maxDelay));
        Assert.Equal(TimeSpan.FromSeconds(8), RetryBackoff.DelayFor(3, baseDelay, maxDelay));
        Assert.Equal(TimeSpan.FromSeconds(10), RetryBackoff.DelayFor(4, baseDelay, maxDelay));
        Assert.Equal(TimeSpan.FromSeconds(10), RetryBackoff.DelayFor(10, baseDelay, maxDelay));
    }

    [Fact]
    public void When_base_equals_max_every_attempt_returns_base()
    {
        var delay = TimeSpan.FromSeconds(5);
        Assert.Equal(delay, RetryBackoff.DelayFor(1, delay, delay));
        Assert.Equal(delay, RetryBackoff.DelayFor(5, delay, delay));
    }
}

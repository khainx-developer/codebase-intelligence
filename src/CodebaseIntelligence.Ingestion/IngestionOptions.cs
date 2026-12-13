namespace CodebaseIntelligence.Ingestion;

public sealed class IngestionOptions
{
    public const string SectionName = "Ingestion";

    public int MaxAttempts { get; init; } = 3;

    public int BatchSize { get; init; } = 500;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan LeaseTimeout { get; init; } = TimeSpan.FromMinutes(15);

    public TimeSpan RetryBaseDelay { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan RetryMaxDelay { get; init; } = TimeSpan.FromSeconds(60);
}

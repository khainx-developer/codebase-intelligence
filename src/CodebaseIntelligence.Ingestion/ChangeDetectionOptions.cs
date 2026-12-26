namespace CodebaseIntelligence.Ingestion;

public sealed class ChangeDetectionOptions
{
    public const string SectionName = "ChangeDetection";

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMinutes(5);

    public int MaxCommitsPerRun { get; init; } = 500;
}

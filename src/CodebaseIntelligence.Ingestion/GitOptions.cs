using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Ingestion;

public sealed class GitOptions
{
    public const string SectionName = "Git";

    [Required]
    public string MirrorRoot { get; init; } = string.Empty;

    [Required]
    public string WorkRoot { get; init; } = string.Empty;

    public long MaxFileSizeBytes { get; init; } = 1_048_576;

    public TimeSpan ProcessTimeout { get; init; } = TimeSpan.FromMinutes(5);

    public string GitExecutable { get; init; } = "git";
}

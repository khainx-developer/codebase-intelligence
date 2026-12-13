using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Infrastructure.Artifacts;

public sealed class ArtifactStoreOptions
{
    public const string SectionName = "ArtifactStore";

    [Required]
    public string RootPath { get; set; } = string.Empty;
}

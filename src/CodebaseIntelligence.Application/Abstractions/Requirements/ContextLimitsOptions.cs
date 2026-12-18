using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Application.Abstractions.Requirements;

/// <summary>Caps on the text one requirements or documentation call returns. Every cap must be positive.</summary>
public sealed class ContextLimitsOptions
{
    public const string SectionName = "ContextLimits";

    [Range(1, 1_000_000)]
    public int MaxSectionTextChars { get; set; } = 20_000;

    [Range(1, 1_000_000)]
    public int MaxDescriptionChars { get; set; } = 10_000;

    [Range(1, 1_000_000)]
    public int MaxCommentChars { get; set; } = 2_000;

    [Range(1, 1_000)]
    public int MaxComments { get; set; } = 20;

    [Range(1, 1_000)]
    public int MaxLinks { get; set; } = 50;
}

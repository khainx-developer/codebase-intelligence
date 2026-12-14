using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Analysis.TypeScript;

public sealed class TypeScriptAnalyzerOptions
{
    public const string SectionName = "TypeScriptAnalyzer";

    [Required]
    public string NodePath { get; set; } = "node";

    public string ToolDirectory { get; set; } = string.Empty;

    public string? ToolScriptPath { get; set; }

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(120);

    public int MaxOutputBytes { get; set; } = 16 * 1024 * 1024;
}

using System.Text.RegularExpressions;
using CodebaseIntelligence.Analysis.Abstractions;

namespace CodebaseIntelligence.Analysis.DotNet;

/// <summary>
/// Maps a Roslyn workspace diagnostic to a severity. NuGet vulnerability audit findings are advisories about packages,
/// not failures to load a project, so they are warnings even though the workspace reports them as failures.
/// </summary>
internal static class WorkspaceDiagnosticSeverity
{
    private static readonly Regex NuGetAuditFinding = new(
        @"\bNU190[1-4]\b|known (low|moderate|high|critical) severity vulnerability",
        RegexOptions.CultureInvariant);

    public static AnalysisSeverity For(bool isFailure, string message) =>
        isFailure && !NuGetAuditFinding.IsMatch(message) ? AnalysisSeverity.Error : AnalysisSeverity.Warning;
}

namespace CodebaseIntelligence.Analysis.Abstractions;

public enum AnalysisSeverity
{
    Info,
    Warning,
    Error,
}

/// <summary>
/// A problem that limits what was extracted: an unreadable project, a project that did not load, or a reference that
/// could not be bound. Diagnostics never abort the run.
/// </summary>
public sealed record AnalysisDiagnostic(AnalysisSeverity Severity, string Code, string Message, string? Path, int? Line);

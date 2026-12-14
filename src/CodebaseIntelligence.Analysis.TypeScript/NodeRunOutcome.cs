namespace CodebaseIntelligence.Analysis.TypeScript;

internal enum NodeRunOutcome
{
    Completed,
    TimedOut,
    OutputTooLarge,
    NonZeroExit,
    NodeNotFound,
}

internal sealed record NodeRunResult(NodeRunOutcome Outcome, byte[]? Stdout, int? ExitCode, string? Detail);

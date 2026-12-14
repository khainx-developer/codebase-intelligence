using CodebaseIntelligence.Analysis.Abstractions;

namespace CodebaseIntelligence.Analysis.TypeScript;

internal static class ProcessFailureDiagnostics
{
    public static CodeExtractionResult ForOutcome(NodeRunOutcome outcome, NodeRunResult result, TypeScriptAnalyzerOptions options) =>
        outcome switch
        {
            NodeRunOutcome.TimedOut => Empty(
                "timeout",
                $"TypeScript analyzer timed out after {options.Timeout.TotalSeconds:0} seconds."),
            NodeRunOutcome.OutputTooLarge => Empty(
                "output-too-large",
                $"TypeScript analyzer output exceeded the {options.MaxOutputBytes} byte limit."),
            NodeRunOutcome.NodeNotFound => Empty(
                "node-missing",
                $"Node executable '{options.NodePath}' was not found on PATH."),
            NodeRunOutcome.NonZeroExit => Empty(
                "node-exit",
                $"TypeScript analyzer exited with code {result.ExitCode}: {result.Detail ?? "no details"}"),
            _ => Empty("node-exit", "TypeScript analyzer failed."),
        };

    public static CodeExtractionResult InvalidOutput(string message) =>
        Empty("invalid-output", message);

    private static CodeExtractionResult Empty(string code, string message) =>
        new([], [], [new AnalysisDiagnostic(AnalysisSeverity.Error, code, message, null, null)]);
}

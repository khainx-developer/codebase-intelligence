using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Mcp;

internal sealed class ToolOutcomeRecorder
{
    public ToolCallOutcome? Outcome { get; private set; }

    public void Record(ToolCallOutcome outcome) => Outcome = outcome;
}

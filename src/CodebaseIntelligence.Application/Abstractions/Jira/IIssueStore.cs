using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Jira;

public interface IIssueStore
{
    Task<DateTimeOffset?> GetCheckpointAsync(WorkspaceId workspace, string projectKey, CancellationToken ct);

    /// <summary>
    /// One transaction: upsert the issues, replace their criteria, comments and outgoing edges, and write the checkpoint.
    /// Nothing is stored when it fails.
    /// </summary>
    Task SaveRunAsync(
        WorkspaceId workspace,
        string projectKey,
        IReadOnlyList<IssueSnapshot> issues,
        DateTimeOffset newCheckpoint,
        CancellationToken ct);
}

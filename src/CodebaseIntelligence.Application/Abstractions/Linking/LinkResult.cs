namespace CodebaseIntelligence.Application.Abstractions.Linking;

/// <param name="Stored">Link rows inserted or refreshed by this run; an identical re-run reports 0.</param>
/// <param name="ResolvedToIssue">Stored Jira links whose issue is already ingested.</param>
/// <param name="UnresolvedJiraTargets">Stored Jira links kept as an external key because the issue is not ingested yet.</param>
/// <param name="UnknownProjectKeys">Distinct key prefixes that matched the key pattern but are not a known Jira project; nothing is stored for them.</param>
/// <param name="UnresolvedPaths">Distinct (source, path) mentions that match no current file of the repository; nothing is stored for them.</param>
/// <param name="Warnings">At most <see cref="LinkLimits.MaxWarnings"/> messages.</param>
/// <param name="Candidates">Candidate rows inserted by this run; an identical re-run reports 0. Not included in <paramref name="Stored"/>.</param>
public sealed record LinkResult(
    int Stored,
    int ResolvedToIssue,
    int UnresolvedJiraTargets,
    int UnknownProjectKeys,
    int UnresolvedPaths,
    IReadOnlyList<string> Warnings,
    int Candidates = 0);

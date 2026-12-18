using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Requirements;

internal sealed class FakeIssueReader : IIssueReader
{
    public List<IssueRow> Issues { get; } = [];
    public List<AcceptanceCriterionRow> Criteria { get; } = [];
    public List<IssueCommentRow> Comments { get; } = [];
    public List<RequirementHitRow> Hits { get; } = [];
    public string? LastExactKey { get; private set; }
    public int Calls { get; private set; }

    public Task<IssueRow?> GetByKeyAsync(WorkspaceId ws, string key, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Issues.SingleOrDefault(i => i.Key == key));
    }

    public Task<IReadOnlyList<IssueRow>> GetByKeysAsync(WorkspaceId ws, IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<IssueRow>>(Issues.Where(i => keys.Contains(i.Key)).ToList());
    }

    public Task<IReadOnlyList<IssueRow>> GetByIdsAsync(WorkspaceId ws, IReadOnlyCollection<IssueId> ids, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<IssueRow>>(Issues.Where(i => ids.Contains(i.Id)).ToList());
    }

    public Task<IReadOnlyList<AcceptanceCriterionRow>> GetCriteriaAsync(WorkspaceId ws, IssueId issue, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<AcceptanceCriterionRow>>(Criteria.OrderBy(c => c.Ordinal).ToList());
    }

    public Task<IReadOnlyList<IssueCommentRow>> GetCommentsAsync(WorkspaceId ws, IssueId issue, int take, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<IssueCommentRow>>(Comments.Take(take).ToList());
    }

    public Task<IReadOnlyList<RequirementHitRow>> SearchAsync(
        WorkspaceId ws,
        RequirementSearchFilter filter,
        string tsQuery,
        string? exactKey,
        RequirementCursor? after,
        int take,
        CancellationToken ct)
    {
        Calls++;
        LastExactKey = exactKey;
        var ordered = Hits
            .OrderByDescending(h => h.Score)
            .ThenBy(h => (int)h.SourceType)
            .ThenBy(h => h.Id)
            .Where(h => after is null
                        || h.Score < after.Score
                        || (h.Score == after.Score && (int)h.SourceType > after.SourceOrdinal)
                        || (h.Score == after.Score && (int)h.SourceType == after.SourceOrdinal && h.Id.CompareTo(after.Id) > 0))
            .Take(take)
            .ToList();
        return Task.FromResult<IReadOnlyList<RequirementHitRow>>(ordered);
    }

    public static IssueRow Issue(WorkspaceId ws, string key, string summary = "Summary", string description = "Description") =>
        new(IssueId.For(ws, key), key, "PAY", "Story", "In Progress", summary, description, "https://example.invalid/" + key, DateTimeOffset.UnixEpoch, Origin.SourceSystem);
}

internal sealed class FakeDocumentReader : IDocumentReader
{
    public List<DocumentRow> Documents { get; } = [];
    public List<SectionRow> Sections { get; } = [];
    public List<DocumentHitRow> Hits { get; } = [];
    public int Calls { get; private set; }

    public Task<DocumentRow?> GetDocumentAsync(WorkspaceId ws, DocumentId id, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Documents.SingleOrDefault(d => d.Id == id));
    }

    public Task<IReadOnlyList<DocumentRow>> GetDocumentsAsync(WorkspaceId ws, IReadOnlyCollection<DocumentId> ids, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult<IReadOnlyList<DocumentRow>>(Documents.Where(d => ids.Contains(d.Id)).ToList());
    }

    public Task<SectionRow?> GetSectionAsync(WorkspaceId ws, DocumentId document, SectionId section, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Sections.SingleOrDefault(s => s.DocumentId == document && s.Id == section));
    }

    public Task<SectionRow?> GetSectionByHeadingPathAsync(WorkspaceId ws, DocumentId document, string headingPath, CancellationToken ct)
    {
        Calls++;
        return Task.FromResult(Sections.SingleOrDefault(s => s.DocumentId == document && s.Title == headingPath));
    }

    public Task<IReadOnlyList<DocumentHitRow>> SearchAsync(
        WorkspaceId ws,
        RepositoryId? repository,
        string tsQuery,
        DocumentCursor? after,
        int take,
        CancellationToken ct)
    {
        Calls++;
        var ordered = Hits
            .OrderByDescending(h => h.Score)
            .ThenBy(h => (int)h.SourceType)
            .ThenBy(h => h.Id)
            .Where(h => after is null
                        || h.Score < after.Score
                        || (h.Score == after.Score && (int)h.SourceType > after.SourceOrdinal)
                        || (h.Score == after.Score && (int)h.SourceType == after.SourceOrdinal && h.Id.CompareTo(after.Id) > 0))
            .Take(take)
            .ToList();
        return Task.FromResult<IReadOnlyList<DocumentHitRow>>(ordered);
    }
}

internal sealed class FakeLinkReader : IIssueLinkReader
{
    public List<LinkEdgeRow> Edges { get; } = [];

    public Task<IReadOnlyList<LinkEdgeRow>> GetIssueEdgesAsync(
        WorkspaceId ws,
        IReadOnlyCollection<IssueId> issues,
        IReadOnlyCollection<string> keys,
        int take,
        CancellationToken ct)
    {
        var ids = issues.Select(i => i.Value).ToHashSet();
        return Task.FromResult<IReadOnlyList<LinkEdgeRow>>(Edges
            .Where(e => (e.SourceKind == EntityKind.Issue && ids.Contains(e.SourceId))
                        || (e.TargetKind == EntityKind.Issue && e.TargetId is { } t && ids.Contains(t))
                        || (e.TargetExternalKey is { } k && keys.Contains(k)))
            .OrderBy(e => e.Id.Value)
            .Take(take)
            .ToList());
    }

    public Task<IReadOnlyList<LinkEdgeRow>> GetOutgoingEdgesAsync(
        WorkspaceId ws,
        IReadOnlyCollection<Guid> sourceIds,
        IReadOnlyCollection<RelationshipType> types,
        int take,
        CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<LinkEdgeRow>>(Edges
            .Where(e => sourceIds.Contains(e.SourceId) && types.Contains(e.Type))
            .OrderBy(e => e.Id.Value)
            .Take(take)
            .ToList());
}

/// <summary>Replaces anything that looks like <c>token=...</c> so tests can see what passed through the redactor.</summary>
internal sealed class MarkingRedactor : ISecretRedactor
{
    public string Redact(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"token=\S+", "[REDACTED]");

    public string[] RedactLines(string[] lines) => lines.Select(Redact).ToArray();
}

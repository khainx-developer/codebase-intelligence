using System.Text.RegularExpressions;
using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Requirements;

public sealed partial class RequirementService(
    IIssueReader issues,
    IDocumentReader documents,
    IIssueLinkReader links,
    ISecretRedactor redactor,
    ContextLimitsOptions limits) : IRequirementService
{
    public const int MaxWarnings = 20;
    private const int MaxSnippetChars = 300;
    private const string InversePrefix = "Inverse";
    private const string SharedEpic = "SharedEpic";
    private const string SourceLink = "SourceLink";

    // Order in which related issues are listed; also the SourceOrdinal of the paging cursor.
    private static readonly string[] RelationOrder =
    [
        nameof(RelationshipType.LinksTo),
        InversePrefix + nameof(RelationshipType.LinksTo),
        nameof(RelationshipType.ParentOf),
        InversePrefix + nameof(RelationshipType.ParentOf),
        nameof(RelationshipType.EpicOf),
        InversePrefix + nameof(RelationshipType.EpicOf),
        SharedEpic,
        SourceLink,
    ];

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9_]*-[0-9]+$", RegexOptions.CultureInvariant)]
    private static partial Regex IssueKeyPattern();

    public async Task<ServiceResult<Page<RequirementHit>>> SearchRequirementsAsync(
        WorkspaceId ws,
        string query,
        RequirementFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        if (!SearchQuery.TryParse(query, out var parsed, out var parseError))
        {
            return new(ServiceOutcome.Invalid, null, parseError);
        }

        var (limit, limitWarnings) = PageLimitHelper.Resolve(page.Limit);
        if (limit < 1)
        {
            return new(ServiceOutcome.Invalid, null, "limit must be at least 1.");
        }

        var tsQuery = parsed!.ToTsQuery();
        var trimmed = query.Trim();
        var exactKey = IssueKeyPattern().IsMatch(trimmed) ? trimmed.ToUpperInvariant() : null;
        var fingerprint = $"req:{ws.Value}:{tsQuery}:{exactKey}:{filter.ProjectKey}:{filter.Status}";
        RequirementCursor? after = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecodeWithFingerprint(page.Cursor, fingerprint, out var payload)
                || payload.Rank is not { } rank
                || payload.SourceOrdinal is not { } ordinal
                || payload.EntityId is not { } id)
            {
                return new(ServiceOutcome.Invalid, null, "Invalid cursor.");
            }

            after = new RequirementCursor(rank, ordinal, id);
        }

        var rows = await issues.SearchAsync(
            ws,
            new RequirementSearchFilter(filter.ProjectKey, filter.Status),
            tsQuery,
            exactKey,
            after,
            limit + 1,
            ct);
        var items = rows.Take(limit).Select(ToHit).ToList();
        string? next = null;
        if (rows.Count > limit)
        {
            var last = rows[limit - 1];
            next = PageCursor.EncodeWithFingerprint(
                new CursorPayload(null, last.Score, null, null, last.Id, (int)last.SourceType),
                fingerprint);
        }

        return new(ServiceOutcome.Ok, new Page<RequirementHit>(items, next, next is not null, limitWarnings), null);
    }

    public async Task<ServiceResult<IssueContext>> GetIssueContextAsync(
        WorkspaceId ws,
        string issueKey,
        bool includeComments,
        CancellationToken ct)
    {
        var key = issueKey?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return new(ServiceOutcome.Invalid, null, "issueKey is required.");
        }

        var issue = await issues.GetByKeyAsync(ws, key, ct);
        if (issue is null)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        var warnings = new List<string>();
        var truncated = false;

        var description = Prepare(issue.Description, limits.MaxDescriptionChars, out var descriptionTruncated);
        if (descriptionTruncated)
        {
            truncated = true;
            Warn(warnings, $"description was truncated to {limits.MaxDescriptionChars} characters.");
        }

        var issueView = new IssueView(
            issue.Key,
            issue.ProjectKey,
            issue.IssueType,
            issue.Status,
            redactor.Redact(issue.Summary),
            description,
            descriptionTruncated,
            issue.SourceUrl,
            issue.FetchedVersion,
            issue.Origin,
            JiraEvidence(issue.Key));

        var criteria = new List<CriterionView>();
        foreach (var row in await issues.GetCriteriaAsync(ws, issue.Id, ct))
        {
            var text = Prepare(row.Text, limits.MaxDescriptionChars, out var cut);
            if (cut)
            {
                truncated = true;
                Warn(warnings, $"acceptance criterion {row.Ordinal} was truncated to {limits.MaxDescriptionChars} characters.");
            }

            criteria.Add(new CriterionView(row.Ordinal, text, cut, row.Origin, JiraEvidence(row.Key)));
        }

        List<CommentView>? comments = null;
        if (includeComments)
        {
            comments = [];
            var rows = await issues.GetCommentsAsync(ws, issue.Id, limits.MaxComments + 1, ct);
            if (rows.Count > limits.MaxComments)
            {
                truncated = true;
                Warn(warnings, $"comments were limited to {limits.MaxComments}.");
            }

            foreach (var row in rows.Take(limits.MaxComments))
            {
                var body = Prepare(row.Body, limits.MaxCommentChars, out var cut);
                if (cut)
                {
                    truncated = true;
                    Warn(warnings, $"comment {row.JiraCommentId} was truncated to {limits.MaxCommentChars} characters.");
                }

                comments.Add(new CommentView(
                    row.JiraCommentId,
                    row.Author,
                    row.CreatedAt,
                    body,
                    cut,
                    Origin.SourceSystem,
                    JiraEvidence(issue.Key)));
            }
        }

        var edges = await links.GetIssueEdgesAsync(ws, [issue.Id], [issue.Key], PageLimits.MaxEdges, ct);
        if (edges.Count >= PageLimits.MaxEdges)
        {
            truncated = true;
            Warn(warnings, $"link lookup stopped at the maximum of {PageLimits.MaxEdges} edges.");
        }

        var contextLinks = await BuildLinksAsync(ws, issue, edges, warnings, ct);
        if (contextLinks.Count > limits.MaxLinks)
        {
            truncated = true;
            Warn(warnings, $"links were limited to {limits.MaxLinks}.");
            contextLinks = contextLinks.Take(limits.MaxLinks).ToList();
        }

        return new(
            ServiceOutcome.Ok,
            new IssueContext(issueView, criteria, contextLinks, comments, warnings, truncated),
            null);
    }

    public async Task<ServiceResult<Page<RelatedIssue>>> GetRelatedIssuesAsync(
        WorkspaceId ws,
        string issueKey,
        PageRequest page,
        CancellationToken ct)
    {
        var key = issueKey?.Trim();
        if (string.IsNullOrEmpty(key))
        {
            return new(ServiceOutcome.Invalid, null, "issueKey is required.");
        }

        var (limit, limitWarnings) = PageLimitHelper.Resolve(page.Limit);
        if (limit < 1)
        {
            return new(ServiceOutcome.Invalid, null, "limit must be at least 1.");
        }

        var fingerprint = $"related:{ws.Value}:{key}";
        (int Ordinal, Guid Id)? after = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecodeWithFingerprint(page.Cursor, fingerprint, out var payload)
                || payload.SourceOrdinal is not { } ordinal
                || payload.EntityId is not { } id)
            {
                return new(ServiceOutcome.Invalid, null, "Invalid cursor.");
            }

            after = (ordinal, id);
        }

        var issue = await issues.GetByKeyAsync(ws, key, ct);
        if (issue is null)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        var warnings = new List<string>(limitWarnings);
        var capped = false;
        var edges = await links.GetIssueEdgesAsync(ws, [issue.Id], [issue.Key], PageLimits.MaxEdges, ct);
        capped |= edges.Count >= PageLimits.MaxEdges;

        var candidates = new Dictionary<(Guid Id, string Relation), Candidate>();
        void Add(Guid id, string relation, Origin origin, EvidenceRef evidence)
        {
            if (id != issue.Id.Value)
            {
                candidates.TryAdd((id, relation), new Candidate(id, relation, origin, evidence));
            }
        }

        foreach (var edge in edges.Where(IsIssueToIssue))
        {
            if (IsFrom(edge, issue))
            {
                if (edge.TargetId is { } target)
                {
                    Add(target, edge.Type.ToString(), edge.Origin, EdgeEvidence(ws, edge));
                }
            }
            else
            {
                Add(edge.SourceId, InversePrefix + edge.Type, edge.Origin, EdgeEvidence(ws, edge));
            }
        }

        var epics = edges
            .Where(e => e.Type == RelationshipType.EpicOf && IsFrom(e, issue) && e.TargetId is not null)
            .Select(e => e.TargetId!.Value)
            .Distinct()
            .ToList();
        if (epics.Count > 0)
        {
            var epicEdges = await links.GetIssueEdgesAsync(ws, epics.Select(e => new IssueId(e)).ToList(), [], PageLimits.MaxEdges, ct);
            capped |= epicEdges.Count >= PageLimits.MaxEdges;
            foreach (var edge in epicEdges.Where(e =>
                         e.Type == RelationshipType.EpicOf
                         && e.SourceKind == EntityKind.Issue
                         && e.TargetId is { } target
                         && epics.Contains(target)))
            {
                // The stored edge of the other issue is the evidence; nothing is inferred beyond it.
                Add(edge.SourceId, SharedEpic, edge.Origin, EdgeEvidence(ws, edge));
            }
        }

        var mentionSources = IncomingMentionSources(edges, issue);
        if (mentionSources.Count > 0)
        {
            var coMentions = await links.GetOutgoingEdgesAsync(ws, mentionSources, [RelationshipType.MentionsIssue], PageLimits.MaxEdges, ct);
            capped |= coMentions.Count >= PageLimits.MaxEdges;
            foreach (var edge in coMentions.Where(e => e.TargetKind == EntityKind.Issue && e.TargetId is not null))
            {
                Add(edge.TargetId!.Value, SourceLink, edge.Origin, EdgeEvidence(ws, edge));
            }
        }

        var resolved = (await issues.GetByIdsAsync(ws, candidates.Keys.Select(k => new IssueId(k.Id)).Distinct().ToList(), ct))
            .ToDictionary(i => i.Id.Value);
        var missing = candidates.Count(c => !resolved.ContainsKey(c.Key.Id));
        if (missing > 0)
        {
            Warn(warnings, $"{missing} related issue(s) are not ingested and were left out.");
        }

        var ordered = candidates.Values
            .Where(c => resolved.ContainsKey(c.Id))
            .Select(c => (Ordinal: Array.IndexOf(RelationOrder, c.Relation), Candidate: c))
            .OrderBy(x => x.Ordinal)
            .ThenBy(x => x.Candidate.Id)
            .Where(x => after is not { } a || x.Ordinal > a.Ordinal || (x.Ordinal == a.Ordinal && x.Candidate.Id.CompareTo(a.Id) > 0))
            .ToList();

        var pageItems = ordered.Take(limit).ToList();
        string? next = null;
        if (ordered.Count > limit)
        {
            var last = pageItems[^1];
            next = PageCursor.EncodeWithFingerprint(
                new CursorPayload(null, null, null, null, last.Candidate.Id, last.Ordinal),
                fingerprint);
        }

        if (capped)
        {
            Warn(warnings, $"edge lookup stopped at the maximum of {PageLimits.MaxEdges} edges.");
        }

        var items = pageItems.Select(x =>
        {
            var row = resolved[x.Candidate.Id];
            return new RelatedIssue(row.Key, redactor.Redact(row.Summary), x.Candidate.Relation, x.Candidate.Origin, x.Candidate.Evidence);
        }).ToList();
        return new(ServiceOutcome.Ok, new Page<RelatedIssue>(items, next, next is not null || capped, warnings), null);
    }

    private async Task<List<ContextLink>> BuildLinksAsync(
        WorkspaceId ws,
        IssueRow issue,
        IReadOnlyList<LinkEdgeRow> edges,
        List<string> warnings,
        CancellationToken ct)
    {
        var otherIssueIds = edges
            .Where(IsIssueToIssue)
            .Select(e => IsFrom(e, issue) ? e.TargetId : e.SourceId)
            .OfType<Guid>()
            .Distinct()
            .Select(g => new IssueId(g))
            .ToList();
        var otherIssues = otherIssueIds.Count == 0
            ? []
            : (await issues.GetByIdsAsync(ws, otherIssueIds, ct)).ToDictionary(i => i.Id.Value);

        var documentIds = edges
            .Where(e => e.SourceKind is EntityKind.Section or EntityKind.Document)
            .Select(e => SourceDocumentId(ws, e))
            .OfType<DocumentId>()
            .Distinct()
            .ToList();
        var activeDocuments = documentIds.Count == 0
            ? []
            : (await documents.GetDocumentsAsync(ws, documentIds, ct)).ToDictionary(d => d.Id);

        var mentionSources = IncomingMentionSources(edges, issue);
        var fileEdges = mentionSources.Count == 0
            ? []
            : await links.GetOutgoingEdgesAsync(ws, mentionSources, [RelationshipType.MentionsFile], PageLimits.MaxEdges, ct);

        var result = new List<ContextLink>();
        foreach (var edge in edges)
        {
            var evidence = EdgeEvidence(ws, edge);
            var relation = edge.Type.ToString();

            if (edge.TargetKind is null && edge.TargetExternalKey is not null)
            {
                Warn(warnings, $"a {relation} link to {edge.TargetExternalKey} was recorded before the issue was ingested; run linking again to resolve it.");
                result.Add(new ContextLink(
                    ContextLinkKind.Unresolved,
                    relation,
                    edge.Origin,
                    evidence,
                    edge.LinkEvidence?.Reference,
                    null,
                    edge.TargetExternalKey,
                    null,
                    false));
                continue;
            }

            if (IsIssueToIssue(edge))
            {
                var outgoing = IsFrom(edge, issue);
                var otherId = outgoing ? edge.TargetId : edge.SourceId;
                var label = outgoing ? relation : InversePrefix + relation;
                if (otherId is { } id && otherIssues.TryGetValue(id, out var other))
                {
                    result.Add(new ContextLink(
                        ContextLinkKind.Issue,
                        label,
                        edge.Origin,
                        evidence,
                        redactor.Redact(other.Summary),
                        other.Id.ToString(),
                        other.Key,
                        null,
                        true));
                }
                else
                {
                    Warn(warnings, $"a {label} link points at an issue that is not ingested.");
                    result.Add(new ContextLink(ContextLinkKind.Issue, label, edge.Origin, evidence, null, otherId?.ToString(), null, null, false));
                }

                continue;
            }

            if (edge.Type != RelationshipType.MentionsIssue)
            {
                continue;
            }

            switch (edge.SourceKind)
            {
                case EntityKind.Section:
                    {
                        var documentId = SourceDocumentId(ws, edge);
                        SectionRow? section = null;
                        if (documentId is { } d && activeDocuments.ContainsKey(d))
                        {
                            section = await documents.GetSectionAsync(ws, d, new SectionId(edge.SourceId), ct);
                        }

                        var path = edge.LinkEvidence?.Reference;
                        if (section is null)
                        {
                            Warn(warnings, $"the section that links to this issue in {path} was replaced or its document is inactive.");
                        }
                        else if (edge.LinkEvidence?.DocumentVersion is { } recorded && recorded != section.Version)
                        {
                            Warn(warnings, $"a link in {path} was recorded at version {recorded}; the document is now at version {section.Version}.");
                        }

                        result.Add(new ContextLink(
                            ContextLinkKind.DocumentSection,
                            relation,
                            edge.Origin,
                            evidence,
                            section is null ? null : redactor.Redact(section.Title),
                            edge.SourceId.ToString(),
                            null,
                            path,
                            section is not null));
                        break;
                    }

                case EntityKind.Document:
                    {
                        var document = activeDocuments.GetValueOrDefault(new DocumentId(edge.SourceId));
                        if (document is null)
                        {
                            Warn(warnings, $"a document that links to this issue ({edge.LinkEvidence?.Reference}) is inactive or missing.");
                        }

                        result.Add(new ContextLink(
                            ContextLinkKind.Document,
                            relation,
                            edge.Origin,
                            evidence,
                            document?.SourcePath,
                            edge.SourceId.ToString(),
                            null,
                            edge.LinkEvidence?.Reference,
                            document is not null));
                        break;
                    }

                case EntityKind.Commit or EntityKind.Branch or EntityKind.PullRequest:
                    result.Add(new ContextLink(
                        ContextLinkKind.Code,
                        relation,
                        edge.Origin,
                        evidence,
                        edge.LinkEvidence?.Reference,
                        edge.SourceId.ToString(),
                        null,
                        null,
                        true));
                    break;
            }
        }

        // A code path is linked to the issue when the same source (commit, section, ...) states both the key and the path.
        foreach (var file in fileEdges.Where(f => f.TargetKind == EntityKind.File))
        {
            var found = file.TargetPath is not null;
            if (!found)
            {
                Warn(warnings, "a linked code file is no longer indexed.");
            }

            result.Add(new ContextLink(
                ContextLinkKind.Code,
                file.Type.ToString(),
                file.Origin,
                FileEvidence(file),
                file.TargetPath,
                file.TargetId?.ToString(),
                null,
                file.TargetPath,
                found));
        }

        return result;
    }

    private static List<Guid> IncomingMentionSources(IReadOnlyList<LinkEdgeRow> edges, IssueRow issue) =>
        edges
            .Where(e => e.Type == RelationshipType.MentionsIssue
                        && e.SourceKind != EntityKind.Issue
                        && e.TargetKind == EntityKind.Issue
                        && e.TargetId == issue.Id.Value)
            .Select(e => e.SourceId)
            .Distinct()
            .ToList();

    private static bool IsIssueToIssue(LinkEdgeRow edge) =>
        edge.SourceKind == EntityKind.Issue
        && edge.TargetKind == EntityKind.Issue
        && edge.Type is RelationshipType.EpicOf or RelationshipType.ParentOf or RelationshipType.LinksTo;

    private static bool IsFrom(LinkEdgeRow edge, IssueRow issue) =>
        edge.SourceKind == EntityKind.Issue && edge.SourceId == issue.Id.Value;

    private static DocumentId? SourceDocumentId(WorkspaceId ws, LinkEdgeRow edge)
    {
        if (edge.SourceKind == EntityKind.Document)
        {
            return new DocumentId(edge.SourceId);
        }

        // Section ids are derived from the document, but the stored edge only names the section; the document is
        // recovered from the repository and path in the link evidence by the same deterministic rule.
        return edge.RepositoryId is { } repository && edge.LinkEvidence is { Reference: { Length: > 0 } path }
            ? DocumentId.For(ws, repository, path)
            : null;
    }

    private static EvidenceRef EdgeEvidence(WorkspaceId ws, LinkEdgeRow edge)
    {
        if (edge.LinkEvidence is { } link)
        {
            var isDocument = link.SourceKind is EntityKind.Document or EntityKind.Section;
            var documentId = isDocument ? SourceDocumentId(ws, edge) : null;
            return new EvidenceRef(
                link.JiraKey,
                documentId?.Value,
                link.DocumentVersion,
                link.SourceKind == EntityKind.Section ? edge.SourceId : null,
                edge.RepositoryId?.Value,
                link.CommitSha,
                isDocument ? link.Reference : null,
                link.StartLine,
                link.EndLine);
        }

        // Jira edges carry "jira:<KEY>@<updated>" in the commit column; there is no path or commit to show.
        var marker = edge.Evidence.CommitSha;
        var jiraKey = ParseJiraKey(marker);
        return new EvidenceRef(jiraKey, null, null, null, null, jiraKey is null ? marker : null, null, null, null);
    }

    private static EvidenceRef FileEvidence(LinkEdgeRow edge)
    {
        var link = edge.LinkEvidence;
        var isDocument = link?.SourceKind is EntityKind.Document or EntityKind.Section;
        return new EvidenceRef(
            link?.JiraKey,
            null,
            isDocument ? link?.DocumentVersion : null,
            null,
            edge.RepositoryId?.Value,
            link?.CommitSha ?? edge.TargetCommitSha,
            edge.TargetPath,
            link?.StartLine ?? edge.Evidence.StartLine,
            link?.EndLine ?? edge.Evidence.EndLine);
    }

    private static string? ParseJiraKey(string marker)
    {
        const string prefix = "jira:";
        if (!marker.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var at = marker.IndexOf('@', StringComparison.Ordinal);
        return at > prefix.Length ? marker[prefix.Length..at] : marker[prefix.Length..];
    }

    private RequirementHit ToHit(RequirementHitRow row) =>
        new(
            row.SourceType.ToString(),
            row.IssueKey,
            redactor.Redact(row.Title),
            TextCap.Cap(redactor.Redact(row.Snippet), MaxSnippetChars, out _),
            row.MatchedField,
            Origin.SourceSystem,
            JiraEvidence(row.IssueKey));

    private string Prepare(string text, int max, out bool truncated) =>
        // Redact before cutting so a secret is never split into a fragment the redactor no longer recognises.
        TextCap.Cap(redactor.Redact(text), max, out truncated);

    private static EvidenceRef JiraEvidence(string key) => new(key, null, null, null, null, null, null, null, null);

    private static void Warn(List<string> warnings, string message)
    {
        if (warnings.Count < MaxWarnings && !warnings.Contains(message))
        {
            warnings.Add(message);
        }
    }

    private sealed record Candidate(Guid Id, string Relation, Origin Origin, EvidenceRef Evidence);
}

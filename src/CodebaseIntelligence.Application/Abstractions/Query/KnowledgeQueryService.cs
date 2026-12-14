using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Application.Abstractions.Query;

public sealed class KnowledgeQueryService(IKnowledgeReader reader, IRelationshipReader relationships) : IKnowledgeQueryService
{
    public const string EdgeCapWarning = "dependency traversal stopped at the maximum of 500 edges.";

    public async Task<ServiceResult<Page<SymbolDto>>> FindSymbolsAsync(
        WorkspaceId ws,
        string? name,
        string? qualifiedName,
        SymbolFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        var (limit, limitWarnings) = PageLimitHelper.Resolve(page.Limit);
        if (limit < 1)
        {
            return new(ServiceOutcome.Invalid, null, "limit must be at least 1.");
        }

        var fingerprint = $"exact:{name}:{qualifiedName}:{FilterFingerprint(filter)}";
        SymbolSortKey? after = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecodeWithFingerprint(page.Cursor, fingerprint, out var payload)
                || payload.SymbolId is not { } sid)
            {
                return new(ServiceOutcome.Invalid, null, "Invalid cursor.");
            }

            after = new SymbolSortKey(new SymbolId(sid));
        }

        var rows = await reader.FindByNameAsync(ws, name, qualifiedName, filter, after, limit + 1, ct);
        return MapSymbolPage(rows, limit, fingerprint, limitWarnings);
    }

    public async Task<ServiceResult<Page<SymbolDto>>> SearchSymbolsAsync(
        WorkspaceId ws,
        string query,
        SymbolFilter filter,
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
        var fingerprint = $"fts:{tsQuery}:{FilterFingerprint(filter)}";
        RankKey? after = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecodeWithFingerprint(page.Cursor, fingerprint, out var payload)
                || payload.SymbolId is not { } sid
                || payload.Rank is not { } rank)
            {
                return new(ServiceOutcome.Invalid, null, "Invalid cursor.");
            }

            after = new RankKey(rank, new SymbolId(sid));
        }

        var rows = await reader.SearchAsync(ws, tsQuery, filter, after, limit + 1, ct);
        return MapRankedSymbolPage(rows, limit, fingerprint, limitWarnings);
    }

    public async Task<ServiceResult<Page<FileDto>>> FindFilesAsync(
        WorkspaceId ws,
        string? query,
        FileFilter filter,
        PageRequest page,
        CancellationToken ct)
    {
        string? tsQuery = null;
        if (!string.IsNullOrWhiteSpace(query))
        {
            if (!SearchQuery.TryParse(query, out var parsed, out var parseError))
            {
                return new(ServiceOutcome.Invalid, null, parseError);
            }

            tsQuery = parsed!.ToTsQuery();
        }

        var (limit, limitWarnings) = PageLimitHelper.Resolve(page.Limit);
        if (limit < 1)
        {
            return new(ServiceOutcome.Invalid, null, "limit must be at least 1.");
        }

        var fingerprint = $"files:{tsQuery}:{FileFilterFingerprint(filter)}";
        FileSortKey? after = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecodeWithFingerprint(page.Cursor, fingerprint, out var payload)
                || payload.SymbolId is not { } fid)
            {
                return new(ServiceOutcome.Invalid, null, "Invalid cursor.");
            }

            after = new FileSortKey(new FileId(fid));
        }

        var rows = await reader.FindFilesAsync(ws, tsQuery, filter, after, limit + 1, ct);
        var items = rows.Take(limit).Select(ToFileDto).ToList();
        string? next = null;
        if (rows.Count > limit)
        {
            var last = items[^1];
            next = PageCursor.EncodeWithFingerprint(new CursorPayload(last.Id.Value, null, null, null), fingerprint);
        }

        return new(ServiceOutcome.Ok, new Page<FileDto>(items, next, false, limitWarnings), null);
    }

    public async Task<ServiceResult<SymbolDetailDto>> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct)
    {
        var row = await reader.GetSymbolAsync(ws, id, ct);
        if (row is null)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        return new(ServiceOutcome.Ok, ToDetailDto(row), null);
    }

    public async Task<ServiceResult<Page<DependencyEdgeDto>>> GetDependenciesAsync(
        WorkspaceId ws,
        SymbolId id,
        int? depth,
        PageRequest page,
        CancellationToken ct)
    {
        var maxDepth = depth ?? PageLimits.DefaultDepth;
        if (maxDepth < 1 || maxDepth > PageLimits.MaxDepth)
        {
            return new(ServiceOutcome.Invalid, null, $"depth must be between 1 and {PageLimits.MaxDepth}.");
        }

        var (limit, limitWarnings) = PageLimitHelper.Resolve(page.Limit);
        if (limit < 1)
        {
            return new(ServiceOutcome.Invalid, null, "limit must be at least 1.");
        }

        var fingerprint = $"deps:{id}:{maxDepth}";
        CursorPayload? startCursor = null;
        if (page.Cursor is not null)
        {
            if (!PageCursor.TryDecodeWithFingerprint(page.Cursor, fingerprint, out var payload))
            {
                return new(ServiceOutcome.Invalid, null, "Invalid cursor.");
            }

            startCursor = payload;
        }

        var exists = await reader.GetSymbolAsync(ws, id, ct);
        if (exists is null)
        {
            return new(ServiceOutcome.NotFound, null, null);
        }

        var allEdges = new List<DependencyEdgeDto>();
        var visitedNodes = new HashSet<SymbolId> { id };
        var seenEdges = new HashSet<RelationshipId>();
        var frontier = new List<SymbolId> { id };
        var truncatedByCap = false;
        var warnings = new List<string>(limitWarnings);

        for (var d = 1; d <= maxDepth && frontier.Count > 0; d++)
        {
            if (allEdges.Count >= PageLimits.MaxEdges)
            {
                truncatedByCap = true;
                break;
            }

            var take = PageLimits.MaxEdges - allEdges.Count;
            var batch = await relationships.OutgoingAsync(ws, frontier, take, ct);
            frontier = [];

            foreach (var edge in batch.OrderBy(e => e.Id.Value))
            {
                if (!seenEdges.Add(edge.Id))
                {
                    continue;
                }

                allEdges.Add(ToDependencyEdge(edge, d));
                if (allEdges.Count >= PageLimits.MaxEdges)
                {
                    truncatedByCap = true;
                    break;
                }

                if (edge.TargetSymbolId is { } target && visitedNodes.Add(target))
                {
                    frontier.Add(target);
                }
            }

            if (truncatedByCap)
            {
                break;
            }
        }

        if (truncatedByCap)
        {
            warnings.Add(EdgeCapWarning);
        }

        var ordered = allEdges.OrderBy(e => e.Depth).ThenBy(e => e.Id.Value).ToList();
        var skip = 0;
        if (startCursor?.RelationshipId is { } lastRel)
        {
            var idx = ordered.FindIndex(e => e.Id.Value == lastRel);
            skip = idx >= 0 ? idx + 1 : 0;
        }

        var pageItems = ordered.Skip(skip).Take(limit).ToList();
        string? nextCursor = null;
        if (skip + limit < ordered.Count)
        {
            var last = pageItems[^1];
            nextCursor = PageCursor.EncodeWithFingerprint(
                new CursorPayload(null, null, last.Id.Value, last.Depth),
                fingerprint);
        }

        return new(
            ServiceOutcome.Ok,
            new Page<DependencyEdgeDto>(pageItems, nextCursor, truncatedByCap, warnings),
            null);
    }

    private static ServiceResult<Page<SymbolDto>> MapSymbolPage(
        IReadOnlyList<SymbolRow> rows,
        int limit,
        string fingerprint,
        IReadOnlyList<string> limitWarnings)
    {
        var items = rows.Take(limit).Select(ToSymbolDto).ToList();
        string? next = null;
        if (rows.Count > limit)
        {
            var last = items[^1];
            next = PageCursor.EncodeWithFingerprint(new CursorPayload(last.Id.Value, null, null, null), fingerprint);
        }

        return new(ServiceOutcome.Ok, new Page<SymbolDto>(items, next, false, limitWarnings), null);
    }

    private static ServiceResult<Page<SymbolDto>> MapRankedSymbolPage(
        IReadOnlyList<RankedSymbolRow> rows,
        int limit,
        string fingerprint,
        IReadOnlyList<string> limitWarnings)
    {
        var items = rows.Take(limit).Select(r => ToSymbolDto(r.Row)).ToList();
        string? next = null;
        if (rows.Count > limit)
        {
            var lastRow = rows[limit - 1];
            next = PageCursor.EncodeWithFingerprint(
                new CursorPayload(lastRow.Row.Id.Value, lastRow.Rank, null, null),
                fingerprint);
        }

        return new(ServiceOutcome.Ok, new Page<SymbolDto>(items, next, false, limitWarnings), null);
    }

    private static SymbolDto ToSymbolDto(SymbolRow row) =>
        new(
            row.Id,
            row.Name,
            row.QualifiedName,
            row.Kind,
            row.Language,
            row.RepositoryId,
            new EvidenceDto(row.RepositoryId, row.FileId, row.Path, row.CommitSha, row.StartLine, row.EndLine));

    private static SymbolDetailDto ToDetailDto(SymbolDetailRow row) =>
        new(
            row.Id,
            row.Name,
            row.QualifiedName,
            row.Kind,
            row.Language,
            row.RepositoryId,
            new EvidenceDto(row.RepositoryId, row.FileId, row.Path, row.CommitSha, row.StartLine, row.EndLine),
            row.Signature,
            row.Accessibility,
            row.ParentId,
            Origin.Deterministic,
            row.ExtractionMethod,
            row.AnalyzerVersion);

    private static FileDto ToFileDto(FileRow row) =>
        new(row.Id, row.RepositoryId, row.Path, row.Language, row.CommitSha);

    private static DependencyEdgeDto ToDependencyEdge(EdgeRow edge, int depth) =>
        new(
            edge.Id,
            depth,
            edge.SourceId,
            edge.Type,
            edge.TargetSymbolId,
            edge.TargetExternalKey,
            edge.Origin,
            edge.Confidence,
            new EvidenceDto(
                edge.RepositoryId,
                edge.EvidenceFileId,
                edge.EvidencePath,
                edge.CommitSha,
                edge.StartLine,
                edge.EndLine),
            edge.ExtractionMethod,
            edge.AnalyzerVersion);

    private static string FilterFingerprint(SymbolFilter f) =>
        $"{f.Repository?.Value}:{f.Kind}:{f.Language}";

    private static string FileFilterFingerprint(FileFilter f) =>
        $"{f.Repository?.Value}:{f.Language}";
}

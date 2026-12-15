using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Jira;

internal sealed class IssueStore(AppDbContext db, TimeProvider time) : IIssueStore
{
    private const string ExtractionMethod = "jira-rest-v3";
    private const string ConnectorVersion = "jira-connector/1";

    public async Task<DateTimeOffset?> GetCheckpointAsync(WorkspaceId workspace, string projectKey, CancellationToken ct) =>
        await db.JiraSyncCheckpoints.AsNoTracking()
            .Where(c => c.WorkspaceId == workspace && c.ProjectKey == projectKey)
            .Select(c => (DateTimeOffset?)c.UpdatedAtCheckpoint)
            .SingleOrDefaultAsync(ct);

    public async Task SaveRunAsync(
        WorkspaceId workspace,
        string projectKey,
        IReadOnlyList<IssueSnapshot> issues,
        DateTimeOffset newCheckpoint,
        CancellationToken ct)
    {
        // A retried page or an overlap window can return an issue twice; the newest payload wins.
        var latest = issues
            .GroupBy(i => i.Key, StringComparer.Ordinal)
            .Select(g => g.OrderBy(i => i.Updated).Last())
            .ToList();
        var issueIds = latest.ToDictionary(i => i.Key, i => IssueId.For(workspace, i.Key), StringComparer.Ordinal);

        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var ids = issueIds.Values.ToList();
        var existing = await db.Issues
            .Where(i => i.WorkspaceId == workspace && ids.Contains(i.Id))
            .ToDictionaryAsync(i => i.Id, ct);

        // Children and outgoing edges are replaced wholesale so removed criteria, comments and links do not linger.
        await db.AcceptanceCriteria.Where(c => c.WorkspaceId == workspace && ids.Contains(c.IssueId)).ExecuteDeleteAsync(ct);
        await db.IssueComments.Where(c => c.WorkspaceId == workspace && ids.Contains(c.IssueId)).ExecuteDeleteAsync(ct);
        var sourceGuids = ids.Select(i => i.Value).ToList();
        await db.Relationships
            .Where(r => r.WorkspaceId == workspace
                        && r.SourceKind == EntityKind.Issue
                        && sourceGuids.Contains(r.SourceId)
                        && (r.Type == RelationshipType.EpicOf || r.Type == RelationshipType.ParentOf || r.Type == RelationshipType.LinksTo))
            .ExecuteDeleteAsync(ct);

        foreach (var snapshot in latest)
        {
            var issueId = issueIds[snapshot.Key];
            var updated = snapshot.Updated.ToUniversalTime();

            if (existing.TryGetValue(issueId, out var issue))
            {
                issue.ProjectKey = snapshot.ProjectKey;
                issue.IssueType = snapshot.IssueType;
                issue.Status = snapshot.Status;
                issue.Summary = snapshot.Summary;
                issue.Description = snapshot.Description;
                issue.SourceUrl = snapshot.SourceUrl;
                issue.FetchedVersion = updated;
            }
            else
            {
                db.Issues.Add(new Issue
                {
                    Id = issueId,
                    WorkspaceId = workspace,
                    Key = snapshot.Key,
                    ProjectKey = snapshot.ProjectKey,
                    IssueType = snapshot.IssueType,
                    Status = snapshot.Status,
                    Summary = snapshot.Summary,
                    Description = snapshot.Description,
                    SourceUrl = snapshot.SourceUrl,
                    FetchedVersion = updated,
                });
            }

            for (var i = 0; i < snapshot.AcceptanceCriteria.Count; i++)
            {
                db.AcceptanceCriteria.Add(new AcceptanceCriterion
                {
                    Id = AcceptanceCriterionId.For(issueId, i),
                    WorkspaceId = workspace,
                    IssueId = issueId,
                    Ordinal = i,
                    Text = snapshot.AcceptanceCriteria[i],
                    Key = snapshot.Key,
                    SourceUrl = snapshot.SourceUrl,
                    FetchedVersion = updated,
                });
            }

            foreach (var comment in snapshot.Comments)
            {
                db.IssueComments.Add(new IssueComment
                {
                    Id = IssueCommentId.For(issueId, comment.JiraCommentId),
                    WorkspaceId = workspace,
                    IssueId = issueId,
                    JiraCommentId = comment.JiraCommentId,
                    Author = comment.Author,
                    CreatedAt = comment.Created.ToUniversalTime(),
                    Body = comment.Body,
                });
            }

            var evidence = new SourceEvidence(null, JiraEvidence.Marker(snapshot.Key, updated), 0, 0);
            var edges = new Dictionary<RelationshipId, Relationship>();
            if (snapshot.EpicKey is not null)
            {
                AddEdge(edges, workspace, issueId, RelationshipType.EpicOf, snapshot.EpicKey, evidence);
            }

            if (snapshot.ParentKey is not null)
            {
                AddEdge(edges, workspace, issueId, RelationshipType.ParentOf, snapshot.ParentKey, evidence);
            }

            foreach (var link in snapshot.Links)
            {
                AddEdge(edges, workspace, issueId, RelationshipType.LinksTo, link.TargetKey, evidence);
            }

            db.Relationships.AddRange(edges.Values);
        }

        var checkpoint = await db.JiraSyncCheckpoints
            .SingleOrDefaultAsync(c => c.WorkspaceId == workspace && c.ProjectKey == projectKey, ct);
        if (checkpoint is null)
        {
            db.JiraSyncCheckpoints.Add(new JiraSyncCheckpoint
            {
                WorkspaceId = workspace,
                ProjectKey = projectKey,
                UpdatedAtCheckpoint = newCheckpoint.ToUniversalTime(),
                CompletedAt = time.GetUtcNow(),
            });
        }
        else
        {
            checkpoint.UpdatedAtCheckpoint = newCheckpoint.ToUniversalTime();
            checkpoint.CompletedAt = time.GetUtcNow();
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
    }

    private static void AddEdge(
        Dictionary<RelationshipId, Relationship> edges,
        WorkspaceId workspace,
        IssueId source,
        RelationshipType type,
        string targetKey,
        SourceEvidence evidence)
    {
        var target = IssueId.For(workspace, targetKey);
        var id = RelationshipId.For(EntityKind.Issue, source.Value, type, EntityKind.Issue, target.Value, null);

        // Several Jira link types can point at the same issue; they collapse into one edge.
        edges.TryAdd(id, new Relationship
        {
            Id = id,
            WorkspaceId = workspace,
            RepositoryId = null,
            SourceKind = EntityKind.Issue,
            SourceId = source.Value,
            Type = type,
            TargetKind = EntityKind.Issue,
            TargetId = target.Value,
            Origin = Origin.SourceSystem,
            Confidence = Confidence.High,
            Evidence = evidence,
            ExtractionMethod = ExtractionMethod,
            AnalyzerVersion = ConnectorVersion,
            ValidFromVersion = 0,
        });
    }
}

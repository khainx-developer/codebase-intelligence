using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Documents;
using CodebaseIntelligence.Infrastructure.Jira;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests.Requirements;

/// <summary>Seeds through the real stores so the readers see exactly what ingestion writes.</summary>
internal static class RequirementTestData
{
    public static readonly DateTimeOffset Updated = new(2024, 5, 1, 10, 0, 0, TimeSpan.Zero);

    public static async Task<WorkspaceId> NewWorkspaceAsync(PostgresFixture postgres, CancellationToken ct)
    {
        await using var db = postgres.CreateContext();
        var workspace = new Workspace { Id = WorkspaceId.New(), Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = DateTimeOffset.UtcNow };
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync(ct);
        return workspace.Id;
    }

    public static async Task<RepositoryId> NewRepositoryAsync(PostgresFixture postgres, WorkspaceId ws, CancellationToken ct)
    {
        await using var db = postgres.CreateContext();
        var repository = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = ws,
            Name = "repo-" + Guid.NewGuid().ToString("N"),
            Location = "https://example.invalid/repo",
            DefaultBranch = "main",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Repositories.Add(repository);
        await db.SaveChangesAsync(ct);
        return repository.Id;
    }

    public static IssueSnapshot Issue(
        string key,
        string summary = "Summary",
        string description = "Description",
        string project = "PAY",
        string status = "In Progress",
        string[]? criteria = null,
        string[]? comments = null,
        string? epic = null,
        string? parent = null,
        string[]? links = null) =>
        new(
            key,
            project,
            "Story",
            status,
            summary,
            description,
            $"https://example.atlassian.net/browse/{key}",
            Updated,
            criteria ?? [],
            (comments ?? []).Select((body, i) => new IssueCommentSnapshot($"c{i}", "Ada", Updated.AddMinutes(i), body)).ToList(),
            epic,
            parent,
            (links ?? []).Select(l => new IssueLinkSnapshot(l, "Blocks")).ToList());

    public static async Task SaveIssuesAsync(PostgresFixture postgres, WorkspaceId ws, CancellationToken ct, params IssueSnapshot[] issues)
    {
        await using var db = postgres.CreateContext();
        var projects = issues.Select(i => i.ProjectKey).Distinct();
        foreach (var project in projects)
        {
            await new IssueStore(db, TimeProvider.System)
                .SaveRunAsync(ws, project, issues.Where(i => i.ProjectKey == project).ToList(), Updated, ct);
        }
    }

    public static SectionSnapshot Section(int ordinal, int? parent, int level, string title, string text, int start = 1, int end = 5) =>
        new(ordinal, parent, level, title, text, start, end);

    public static async Task SaveDocumentAsync(
        PostgresFixture postgres,
        WorkspaceId ws,
        RepositoryId repository,
        string path,
        IReadOnlyList<SectionSnapshot> sections,
        CancellationToken ct,
        string hash = "hash-1")
    {
        await using var db = postgres.CreateContext();
        await new DocumentStore(db).SaveRunAsync(
            ws,
            repository,
            [new DocumentSnapshot(path, hash, sections)],
            new HashSet<string>([path]),
            true,
            ct);
    }

    /// <summary>One run for all documents: a run deactivates every stored document of the repository it did not see.</summary>
    public static async Task SaveDocumentsAsync(
        PostgresFixture postgres,
        WorkspaceId ws,
        RepositoryId repository,
        IReadOnlyDictionary<string, IReadOnlyList<SectionSnapshot>> documents,
        CancellationToken ct)
    {
        await using var db = postgres.CreateContext();
        await new DocumentStore(db).SaveRunAsync(
            ws,
            repository,
            documents.Select(d => new DocumentSnapshot(d.Key, "hash-" + d.Key, d.Value)).ToList(),
            new HashSet<string>(documents.Keys),
            true,
            ct);
    }

    public static string TsQuery(string text)
    {
        Assert.True(SearchQuery.TryParse(text, out var query, out _));
        return query!.ToTsQuery();
    }

    public static async Task DeactivateDocumentAsync(PostgresFixture postgres, WorkspaceId ws, CancellationToken ct)
    {
        await using var db = postgres.CreateContext();
        await db.Documents.Where(d => d.WorkspaceId == ws).ExecuteUpdateAsync(s => s.SetProperty(d => d.IsActive, false), ct);
    }
}

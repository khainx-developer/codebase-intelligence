using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests.Git;

internal static class GitStoreTestData
{
    public static readonly DateTimeOffset T1 = new(2024, 5, 1, 10, 0, 0, TimeSpan.Zero);

    public static async Task<(WorkspaceId Workspace, RepositoryId Repository)> NewWorkspaceAndRepoAsync(PostgresFixture postgres, CancellationToken ct)
    {
        await using var db = postgres.CreateContext();
        var workspace = new Workspace { Id = WorkspaceId.New(), Name = "ws-" + Guid.NewGuid().ToString("N"), CreatedAt = T1 };
        db.Workspaces.Add(workspace);
        var repo = new Repository { Id = RepositoryId.New(), WorkspaceId = workspace.Id, Name = "repo", Location = "/tmp/repo", CreatedAt = T1 };
        db.Repositories.Add(repo);
        await db.SaveChangesAsync(ct);
        return (workspace.Id, repo.Id);
    }

    public static async Task<RepositoryId> NewRepoAsync(PostgresFixture postgres, WorkspaceId workspace, CancellationToken ct)
    {
        await using var db = postgres.CreateContext();
        var repo = new Repository { Id = RepositoryId.New(), WorkspaceId = workspace, Name = "repo2", Location = "/tmp/repo2", CreatedAt = T1 };
        db.Repositories.Add(repo);
        await db.SaveChangesAsync(ct);
        return repo.Id;
    }

    public static string Sha(int n) => n.ToString("x40", System.Globalization.CultureInfo.InvariantCulture);

    public static GitCommitInfo Commit(int n, params GitFileChange[] files) =>
        new(Sha(n), n == 1 ? [] : [Sha(n - 1)], "Ada", "ada@example.com", T1.AddMinutes(n), T1.AddMinutes(n), "Commit " + n,
            files.Length > 0 ? files : [new GitFileChange($"src/f{n}.cs", null, GitFileChangeType.Modified)]);
}

internal sealed class FixedWorkspace(WorkspaceId id) : CodebaseIntelligence.Application.Abstractions.ICurrentWorkspace
{
    public WorkspaceId? WorkspaceId { get; set; } = id;
}

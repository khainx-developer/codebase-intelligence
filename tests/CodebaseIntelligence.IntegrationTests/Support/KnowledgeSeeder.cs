using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.IntegrationTests.Support;

internal static class KnowledgeSeeder
{
    internal sealed record SeededSymbol(
        WorkspaceId WorkspaceId,
        RepositoryId RepositoryId,
        SymbolId SymbolId,
        string Name,
        string QualifiedName,
        string Path);

    public static async Task<Workspace> EnsureWorkspaceAsync(AppDbContext db, string? name = null, CancellationToken ct = default)
    {
        var ws = new Workspace
        {
            Id = WorkspaceId.New(),
            Name = name ?? "ws-" + Guid.NewGuid().ToString("N"),
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Workspaces.Add(ws);
        await db.SaveChangesAsync(ct);
        return ws;
    }

    public static async Task<Repository> AddRepositoryAsync(
        AppDbContext db,
        WorkspaceId workspaceId,
        string name,
        CancellationToken ct = default)
    {
        var repo = new Repository
        {
            Id = RepositoryId.New(),
            WorkspaceId = workspaceId,
            Name = name,
            Location = "https://example.invalid/" + name,
            DefaultBranch = "main",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Repositories.Add(repo);
        await db.SaveChangesAsync(ct);
        return repo;
    }

    public static async Task<SeededSymbol> SeedSymbolAsync(
        AppDbContext db,
        WorkspaceId workspaceId,
        RepositoryId repositoryId,
        string name,
        string qualifiedName,
        CancellationToken ct = default)
    {
        var version = await db.KnowledgeVersions
            .SingleOrDefaultAsync(v => v.RepositoryId == repositoryId && v.Status == KnowledgeVersionStatus.Published, ct);
        if (version is null)
        {
            version = new KnowledgeVersion
            {
                Id = KnowledgeVersionId.New(),
                WorkspaceId = workspaceId,
                RepositoryId = repositoryId,
                Number = 1,
                CommitSha = new string('c', 40),
                Status = KnowledgeVersionStatus.Published,
                CreatedAt = DateTimeOffset.UtcNow,
                PublishedAt = DateTimeOffset.UtcNow,
            };
            db.KnowledgeVersions.Add(version);
            await db.SaveChangesAsync(ct);
        }
        var path = $"src/{name}.cs";
        var fileId = FileId.For(repositoryId, path, 1);
        var file = new SourceFile
        {
            Id = fileId,
            WorkspaceId = workspaceId,
            RepositoryId = repositoryId,
            Path = path,
            Language = SourceLanguage.CSharp,
            ContentHash = new string('h', 64),
            SizeBytes = 10,
            CommitSha = version.CommitSha,
            ValidFromVersion = 1,
        };
        var key = $"k:{qualifiedName}";
        var symbolId = SymbolId.For(repositoryId, key);
        var symbol = new Symbol
        {
            Id = symbolId,
            WorkspaceId = workspaceId,
            RepositoryId = repositoryId,
            FileId = fileId,
            Key = key,
            Name = name,
            QualifiedName = qualifiedName,
            Kind = SymbolKind.Class,
            Language = SourceLanguage.CSharp,
            Evidence = new SourceEvidence(fileId, version.CommitSha, 1, 5),
            ExtractionMethod = "test",
            AnalyzerVersion = "0",
            ValidFromVersion = 1,
            Signature = name,
        };
        db.AddRange(file, symbol);
        await db.SaveChangesAsync(ct);
        return new SeededSymbol(workspaceId, repositoryId, symbolId, name, qualifiedName, path);
    }

    public static async Task SeedOutgoingEdgesAsync(
        AppDbContext db,
        WorkspaceId workspaceId,
        RepositoryId repositoryId,
        SymbolId sourceId,
        int count,
        CancellationToken ct = default)
    {
        var edges = new List<Relationship>(count);
        for (var i = 0; i < count; i++)
        {
            edges.Add(new Relationship
            {
                Id = RelationshipId.For(EntityKind.Symbol, sourceId.Value, RelationshipType.References, null, null, $"ext:{i}"),
                WorkspaceId = workspaceId,
                RepositoryId = repositoryId,
                SourceKind = EntityKind.Symbol,
                SourceId = sourceId.Value,
                Type = RelationshipType.References,
                TargetExternalKey = $"ext:{i}",
                Origin = Origin.Deterministic,
                Confidence = Confidence.High,
                Evidence = new SourceEvidence(null, new string('d', 40), 1, 1),
                ExtractionMethod = "test",
                AnalyzerVersion = "0",
                ValidFromVersion = 1,
            });
        }

        db.Relationships.AddRange(edges);
        await db.SaveChangesAsync(ct);
    }
}

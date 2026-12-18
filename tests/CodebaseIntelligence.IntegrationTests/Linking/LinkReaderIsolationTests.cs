using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Linking;
using CodebaseIntelligence.Infrastructure.Query;
using CodebaseIntelligence.IntegrationTests.Support;

namespace CodebaseIntelligence.IntegrationTests.Linking;

/// <summary>The symbol readers must not surface link rows, even ones whose source id equals a symbol id.</summary>
public sealed class LinkReaderIsolationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Symbol_readers_ignore_link_rows_with_new_source_kinds()
    {
        await using var db = postgres.CreateContext();
        var ws = await KnowledgeSeeder.EnsureWorkspaceAsync(db, ct: Ct);
        var repo = await KnowledgeSeeder.AddRepositoryAsync(db, ws.Id, "r", Ct);
        var symbol = await KnowledgeSeeder.SeedSymbolAsync(db, ws.Id, repo.Id, "A", "N.A", Ct);

        var fileTarget = Guid.NewGuid();
        var evidence = new LinkEvidence(repo.Id.ToString(), EntityKind.Section, "docs/a.md", 1, null, 1, 1, null);
        await new LinkStore(db).SaveLinksAsync(
            ws.Id,
            [
                new LinkRecord(repo.Id, EntityKind.Section, symbol.SymbolId.Value, 1, RelationshipType.MentionsFile, "src/A.cs", EntityKind.File, fileTarget, evidence),
                new LinkRecord(repo.Id, EntityKind.Document, symbol.SymbolId.Value, 1, RelationshipType.MentionsIssue, "PAY-1", null, null, evidence with { JiraKey = "PAY-1" }),
            ],
            Ct);

        var edges = await new RelationshipReader(db).OutgoingAsync(ws.Id, [symbol.SymbolId], 50, Ct);
        var neighbours = await new GraphReader(db).NeighboursAsync(ws.Id, [symbol.SymbolId], 2, 50, Ct);

        Assert.Empty(edges);
        Assert.Empty(neighbours);
    }
}

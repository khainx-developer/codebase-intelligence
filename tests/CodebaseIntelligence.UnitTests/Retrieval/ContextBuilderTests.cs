using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Retrieval;

namespace CodebaseIntelligence.UnitTests.Retrieval;

public sealed class ContextBuilderTests
{
    private static readonly RepositoryId Repo = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));

    [Fact]
    public void Build_empty_hits_adds_gap()
    {
        var result = ContextBuilder.Build([], [], budgetTokens: 500, []);
        Assert.Empty(result.Facts);
        Assert.Single(result.Gaps);
        Assert.Equal("no_results", result.Gaps[0].Code);
    }

    [Fact]
    public void Build_truncates_when_budget_exceeded()
    {
        var hits = new[]
        {
            Hit("one", new string('a', 40)),
            Hit("two", new string('b', 40)),
        };

        var result = ContextBuilder.Build(hits, [], budgetTokens: 12, []);

        Assert.Single(result.Facts);
        Assert.True(result.Truncated);
        Assert.Contains(result.Warnings, w => w.Contains("truncated", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Build_keeps_facts_and_ai_inferred_content_in_separate_sections()
    {
        var hits = new[] { Hit("PaymentService.CalculateFee", "public decimal CalculateFee()") };
        var inferred = new[]
        {
            new AiInterpretation
            {
                Id = new InterpretationId(Guid.NewGuid()),
                WorkspaceId = Workspace,
                RepositoryId = Repo,
                SubjectKind = InterpretationSubjectKind.Module,
                Origin = Origin.AiInferred,
                Model = "extractive-v1",
                PromptId = "module-summary",
                PromptVersion = "1",
                InputHash = "hash",
                Summary = "Payments module computes fees.",
                DetailsJson = "{}",
                Evidence = [new EvidenceRef(Repo, "sha", "Payments.csproj", 1, 1)],
                KnowledgeVersion = 7,
                CommitSha = "sha",
                Status = InterpretationStatus.Accepted,
                GeneratedAt = DateTimeOffset.UnixEpoch,
            },
        };

        var result = ContextBuilder.Build(hits, inferred, budgetTokens: 500, []);

        var fact = Assert.Single(result.Facts);
        Assert.Equal("PaymentService.CalculateFee", fact.Title);
        Assert.Equal(1, fact.KnowledgeVersion);
        Assert.Equal("p.cs", fact.Evidence.Path);

        var item = Assert.Single(result.Inferred);
        Assert.Equal(Origin.AiInferred, item.Origin);
        Assert.Equal(InterpretationStatus.Accepted, item.Status);
        Assert.Equal("extractive-v1", item.Model);
        Assert.Equal(7, item.KnowledgeVersion);
        Assert.DoesNotContain(result.Facts, f => f.Title == item.Title);
    }

    private static FusedHit Hit(string title, string snippet) =>
        new(
            "symbol:" + Guid.NewGuid().ToString("D"),
            1f,
            new SymbolId(Guid.NewGuid()),
            null,
            title,
            snippet,
            new EvidenceRef(Repo, "sha", "p.cs", 1, 2),
            1,
            ["fts"],
            null);
}

using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Knowledge.Summaries;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class ExtractiveSummaryGeneratorTests
{
    private readonly ExtractiveSummaryGenerator _generator = new();
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly RepositoryId Repository = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

    [Fact]
    public async Task Generate_creates_module_and_repository_drafts_with_evidence()
    {
        var moduleId = new SymbolId(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"));
        var classId = new SymbolId(Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"));
        var fileId = new FileId(Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"));
        var symbols = new List<ChunkableSymbol>
        {
            new(moduleId, SymbolKind.Module, "Billing", "App.Billing", fileId, "Billing/Module.cs", "sha", 1, 5, "hash"),
            new(classId, SymbolKind.Class, "Invoice", "App.Billing.Invoice", fileId, "Billing/Invoice.cs", "sha", 1, 20, "hash"),
        };
        var files = new List<ChunkableFile>
        {
            new(fileId, "docs/billing.md", "sha", "hash", SourceLanguage.Markdown),
        };
        var input = new SummaryInput(Workspace, Repository, 3, "sha", symbols, files);

        var drafts = await _generator.GenerateAsync(input, CancellationToken.None);

        Assert.Contains(drafts, d => d.Kind == InterpretationSubjectKind.Module && d.Subject == moduleId);
        var repoDraft = Assert.Single(drafts, d => d.Kind == InterpretationSubjectKind.Repository);
        Assert.Contains("symbols", repoDraft.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(repoDraft.Evidence);
        Assert.All(drafts, d => Assert.NotEmpty(d.Evidence));
    }
}

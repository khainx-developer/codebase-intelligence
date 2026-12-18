using CodebaseIntelligence.Application.Abstractions.Documentation;
using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.UnitTests.Requirements;

namespace CodebaseIntelligence.UnitTests.Documentation;

public sealed class DocumentationServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WorkspaceId _ws = WorkspaceId.New();
    private readonly RepositoryId _repo = RepositoryId.New();
    private readonly FakeDocumentReader _documents = new();
    private readonly ContextLimitsOptions _limits = new();

    private DocumentationService Service() => new(_documents, new MarkingRedactor(), _limits);

    private void SeedHits(int count, DocumentSourceType type = DocumentSourceType.Section)
    {
        for (var i = 0; i < count; i++)
        {
            var document = DocumentId.For(_ws, _repo, $"docs/{type}{i}.md");
            var section = SectionId.For(document, 1);
            _documents.Hits.Add(new DocumentHitRow(
                type,
                type == DocumentSourceType.Section ? section.Value : document.Value,
                document.Value,
                type == DocumentSourceType.Section ? section.Value : null,
                _repo,
                2,
                "Title " + i,
                $"docs/{type}{i}.md",
                "snippet",
                3,
                9,
                0.5f,
                "title"));
        }
    }

    private (DocumentId Document, SectionId Section) SeedSection(string text = "Users sign in.")
    {
        var document = DocumentId.For(_ws, _repo, "docs/auth.md");
        var section = SectionId.For(document, 1);
        _documents.Documents.Add(new DocumentRow(document, _repo, "docs/auth.md", "hash", 4, Origin.SourceSystem));
        _documents.Sections.Add(new SectionRow(section, document, _repo, "docs/auth.md", 4, 1, 1, "Login", text, 3, 9, Origin.SourceSystem));
        return (document, section);
    }

    [Fact]
    public async Task Search_paging_returns_every_item_once_across_pages_of_10_10_5()
    {
        SeedHits(25);
        var service = Service();
        var seen = new List<DocumentationHit>();
        string? cursor = null;
        var sizes = new List<int>();
        var truncated = new List<bool>();
        do
        {
            var result = await service.SearchDocumentationAsync(_ws, "deploy", null, new PageRequest(10, cursor), Ct);
            Assert.Equal(ServiceOutcome.Ok, result.Outcome);
            sizes.Add(result.Value!.Items.Count);
            truncated.Add(result.Value.Truncated);
            seen.AddRange(result.Value.Items);
            cursor = result.Value.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal([10, 10, 5], sizes);
        Assert.Equal([true, true, false], truncated);
        Assert.Equal(25, seen.Select(h => h.SectionId).Distinct().Count());
    }

    [Fact]
    public async Task Limit_bounds_and_cursor_binding_match_the_other_search_tools()
    {
        SeedHits(250);
        var service = Service();

        var defaulted = await service.SearchDocumentationAsync(_ws, "deploy", null, new PageRequest(null, null), Ct);
        var clamped = await service.SearchDocumentationAsync(_ws, "deploy", null, new PageRequest(999, null), Ct);
        var zero = await service.SearchDocumentationAsync(_ws, "deploy", null, new PageRequest(0, null), Ct);
        var otherQuery = await service.SearchDocumentationAsync(_ws, "other", null, new PageRequest(5, defaulted.Value!.NextCursor), Ct);
        var otherRepo = await service.SearchDocumentationAsync(_ws, "deploy", _repo, new PageRequest(5, defaulted.Value.NextCursor), Ct);

        Assert.Equal(50, defaulted.Value.Items.Count);
        Assert.Equal(200, clamped.Value!.Items.Count);
        Assert.Contains(PageLimitHelper.MaxLimitWarning, clamped.Value.Warnings);
        Assert.Equal(ServiceOutcome.Invalid, zero.Outcome);
        Assert.Equal(ServiceOutcome.Invalid, otherQuery.Outcome);
        Assert.Equal(ServiceOutcome.Invalid, otherRepo.Outcome);
    }

    [Fact]
    public async Task Hits_are_labelled_document_or_section_and_carry_evidence()
    {
        SeedHits(1, DocumentSourceType.Section);
        SeedHits(1, DocumentSourceType.Document);

        var result = await Service().SearchDocumentationAsync(_ws, "deploy", null, new PageRequest(null, null), Ct);

        Assert.Equal(["Document", "Section"], result.Value!.Items.Select(h => h.SourceType).Order().ToArray());
        Assert.All(result.Value.Items, h =>
        {
            Assert.Equal(Origin.SourceSystem, h.Origin);
            Assert.Equal(h.DocumentId, h.Evidence.DocumentId);
            Assert.Equal(2, h.Evidence.DocumentVersion);
            Assert.Equal(_repo.Value, h.Evidence.RepositoryId);
            Assert.Equal(h.Path, h.Evidence.Path);
            Assert.Equal((3, 9), (h.Evidence.StartLine, h.Evidence.EndLine));
        });
        Assert.Null(result.Value.Items.Single(h => h.SourceType == "Document").SectionId);
    }

    [Fact]
    public async Task A_section_is_found_by_id_or_by_heading_path()
    {
        var (document, section) = SeedSection();
        var service = Service();

        var byId = await service.GetDocumentSectionAsync(_ws, document, section, null, Ct);
        var byPath = await service.GetDocumentSectionAsync(_ws, document, null, "Login", Ct);

        foreach (var result in new[] { byId, byPath })
        {
            Assert.Equal(ServiceOutcome.Ok, result.Outcome);
            Assert.Equal("Users sign in.", result.Value!.Text);
            Assert.Equal(section.Value, result.Value.SectionId);
            Assert.Equal(4, result.Value.Evidence.DocumentVersion);
            Assert.Equal("docs/auth.md", result.Value.Evidence.Path);
            Assert.Equal((3, 9), (result.Value.Evidence.StartLine, result.Value.Evidence.EndLine));
            Assert.False(result.Value.TextTruncated);
        }
    }

    [Fact]
    public async Task Both_or_neither_of_section_id_and_heading_path_is_invalid_before_any_read()
    {
        var (document, section) = SeedSection();
        var service = Service();

        var both = await service.GetDocumentSectionAsync(_ws, document, section, "Login", Ct);
        var neither = await service.GetDocumentSectionAsync(_ws, document, null, null, Ct);
        var blank = await service.GetDocumentSectionAsync(_ws, document, null, "   ", Ct);

        Assert.All(new[] { both, neither, blank }, r => Assert.Equal(ServiceOutcome.Invalid, r.Outcome));
        Assert.Equal(0, _documents.Calls);
    }

    [Fact]
    public async Task A_foreign_or_missing_document_or_section_gives_the_same_not_found()
    {
        var (document, section) = SeedSection();
        var foreign = DocumentId.For(WorkspaceId.New(), RepositoryId.New(), "docs/auth.md");
        var service = Service();

        var missing = await service.GetDocumentSectionAsync(_ws, foreign, section, null, Ct);
        var wrongSection = await service.GetDocumentSectionAsync(_ws, document, SectionId.For(document, 99), null, Ct);
        var wrongPath = await service.GetDocumentSectionAsync(_ws, document, null, "Nope", Ct);

        Assert.Equal(new ServiceResult<DocumentSectionView>(ServiceOutcome.NotFound, null, null), missing);
        Assert.Equal(missing, wrongSection);
        Assert.Equal(missing, wrongPath);
    }

    [Fact]
    public async Task Long_section_text_is_cut_at_the_cap_with_a_warning()
    {
        var (document, section) = SeedSection(new string('x', 100_000));

        var result = await Service().GetDocumentSectionAsync(_ws, document, section, null, Ct);

        var view = result.Value!;
        Assert.Equal(_limits.MaxSectionTextChars, view.Text.Length);
        Assert.True(view.TextTruncated);
        Assert.Contains(view.Warnings, w => w.Contains("section text", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Section_text_passes_through_the_secret_redactor_and_keeps_its_origin()
    {
        var (document, section) = SeedSection("curl with token=abc123");

        var view = await Service().GetDocumentSectionAsync(_ws, document, section, null, Ct);

        Assert.DoesNotContain("abc123", view.Value!.Text, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", view.Value.Text, StringComparison.Ordinal);
        Assert.Equal(Origin.SourceSystem, view.Value.Origin);
    }
}

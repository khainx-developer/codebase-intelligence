using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Knowledge.Summaries;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class SummaryDraftValidatorTests
{
    private readonly SummaryDraftValidator _validator = new();
    private static readonly RepositoryId Repo = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

    [Fact]
    public void Validate_rejects_empty_summary()
    {
        var draft = Draft(summary: "   ", evidence: [Evidence()]);
        var result = _validator.Validate(draft);
        Assert.False(result.IsValid);
        Assert.Contains("required", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validate_rejects_missing_evidence()
    {
        var draft = Draft("Valid summary.", []);
        var result = _validator.Validate(draft);
        Assert.False(result.IsValid);
        Assert.Contains("evidence", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Validate_accepts_summary_with_evidence()
    {
        var draft = Draft("Module overview.", [Evidence()]);
        var result = _validator.Validate(draft);
        Assert.True(result.IsValid);
        Assert.Null(result.Error);
    }

    private static SummaryDraft Draft(string summary, IReadOnlyList<EvidenceRef> evidence) =>
        new(
            InterpretationSubjectKind.Module,
            new SymbolId(Guid.NewGuid()),
            "test",
            "p",
            "1",
            "hash",
            summary,
            "{}",
            evidence);

    private static EvidenceRef Evidence() => new(Repo, "sha", "src/A.cs", 1, 10);
}

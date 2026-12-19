using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class CandidateLinkRulesTests
{
    private static LinkEvidence Evidence(int start = 3, int end = 3) =>
        new("repo", EntityKind.Section, "docs/a.md", 2, null, start, end, "PAY-9");

    [Fact]
    public void Shared_section_signal_is_Low_confidence()
    {
        Assert.Equal(Confidence.Low, CandidateLinkRules.SharedDocumentSectionConfidence);
    }

    [Fact]
    public void Valid_candidate_is_accepted_when_Low_and_Proposed_with_evidence()
    {
        CandidateLinkRules.Validate(Confidence.Low, LinkReviewStatus.Proposed, Evidence());
        CandidateLinkRules.Validate(Confidence.Medium, LinkReviewStatus.Proposed, Evidence());
    }

    [Fact]
    public void High_confidence_is_refused_for_a_candidate()
    {
        var ex = Assert.Throws<ArgumentException>(() =>
            CandidateLinkRules.Validate(Confidence.High, LinkReviewStatus.Proposed, Evidence()));

        Assert.Equal("confidence", ex.ParamName);
    }

    [Theory]
    [InlineData(LinkReviewStatus.Accepted)]
    [InlineData(LinkReviewStatus.Rejected)]
    public void A_new_candidate_cannot_start_reviewed(LinkReviewStatus status)
    {
        Assert.Throws<ArgumentException>(() => CandidateLinkRules.Validate(Confidence.Low, status, Evidence()));
    }

    [Fact]
    public void Candidate_without_provenance_is_refused()
    {
        Assert.Throws<ArgumentNullException>(() =>
            CandidateLinkRules.Validate(Confidence.Low, LinkReviewStatus.Proposed, null));
    }

    [Fact]
    public void Candidate_with_an_invalid_line_range_is_refused()
    {
        Assert.Throws<ArgumentException>(() =>
            CandidateLinkRules.Validate(Confidence.Low, LinkReviewStatus.Proposed, Evidence(start: 5, end: 3)));
    }
}

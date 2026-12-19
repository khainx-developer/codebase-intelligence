namespace CodebaseIntelligence.Domain.Common;

/// <summary>
/// Rules for candidate links (<see cref="Origin.Candidate"/>). A candidate is a proposal, never proof, so it can
/// never be stated as High confidence and it starts <see cref="LinkReviewStatus.Proposed"/>.
/// </summary>
public static class CandidateLinkRules
{
    /// <summary>The only signal in slice 3b: an issue key and a file path named in the same document section. Weak by design.</summary>
    public static Confidence SharedDocumentSectionConfidence => Confidence.Low;

    public static void Validate(Confidence confidence, LinkReviewStatus status, LinkEvidence? evidence)
    {
        if (confidence == Confidence.High)
        {
            throw new ArgumentException("A candidate link can never have High confidence.", nameof(confidence));
        }

        if (status != LinkReviewStatus.Proposed)
        {
            throw new ArgumentException("A new candidate link starts Proposed; only a review changes its status.", nameof(status));
        }

        ArgumentNullException.ThrowIfNull(evidence, nameof(evidence));
        evidence.Validate();
    }
}

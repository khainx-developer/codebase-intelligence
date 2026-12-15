using CodebaseIntelligence.Application.Abstractions.Knowledge;

namespace CodebaseIntelligence.Knowledge.Summaries;

internal sealed class SummaryDraftValidator : ISummaryDraftValidator
{
    public SummaryValidationResult Validate(SummaryDraft draft)
    {
        if (string.IsNullOrWhiteSpace(draft.Summary))
        {
            return new SummaryValidationResult(false, "Summary is required.");
        }

        if (draft.Evidence is null || draft.Evidence.Count == 0)
        {
            return new SummaryValidationResult(false, "At least one evidence reference is required.");
        }

        return new SummaryValidationResult(true, null);
    }
}

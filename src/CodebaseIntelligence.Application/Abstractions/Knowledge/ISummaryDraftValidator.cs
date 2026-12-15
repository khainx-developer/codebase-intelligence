namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public sealed record SummaryValidationResult(bool IsValid, string? Error);

public interface ISummaryDraftValidator
{
    SummaryValidationResult Validate(SummaryDraft draft);
}

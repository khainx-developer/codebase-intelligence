namespace CodebaseIntelligence.Application.Abstractions.Requirements;

/// <summary>
/// Field weights multiplied into <c>ts_rank</c>. One table, so the order of fields is data, not scattered conditionals.
/// The readers read these constants; changing an order here changes it everywhere.
/// </summary>
public static class RankingWeights
{
    /// <summary>An exact issue-key query. Far above any text score, which stays below 1.</summary>
    public const double IssueKeyExact = 100.0;

    public const double IssueSummary = 1.0;
    public const double AcceptanceCriterion = 0.8;
    public const double IssueDescription = 0.5;
    public const double IssueComment = 0.3;

    public const double SectionTitle = 1.0;
    public const double SectionBody = 0.6;
    public const double DocumentPath = 0.3;
}

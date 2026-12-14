namespace CodebaseIntelligence.Application.Abstractions.Query;

public static class PageLimitHelper
{
    public const string MaxLimitWarning = "limit was clamped to the maximum of 200.";

    public static (int Limit, IReadOnlyList<string> Warnings) Resolve(int? requested)
    {
        var warnings = new List<string>();
        var limit = requested ?? PageLimits.Default;
        if (limit < 1)
        {
            return (-1, warnings);
        }

        if (limit > PageLimits.Max)
        {
            warnings.Add(MaxLimitWarning);
            limit = PageLimits.Max;
        }

        return (limit, warnings);
    }
}

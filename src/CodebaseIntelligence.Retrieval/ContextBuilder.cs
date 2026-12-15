using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Retrieval;

internal static class ContextBuilder
{
    public static KnowledgeContextResult Build(
        IReadOnlyList<FusedHit> hits,
        IReadOnlyList<AiInterpretation> inferred,
        int budgetTokens,
        IReadOnlyList<string> warnings)
    {
        budgetTokens = Math.Clamp(budgetTokens, 1, RetrievalLimits.MaxTokenBudget);
        var facts = new List<ContextItem>();
        var inferredItems = new List<InferredItem>();
        var gaps = new List<ContextGap>();
        var localWarnings = warnings.ToList();
        var dropped = 0;

        if (hits.Count == 0)
        {
            gaps.Add(new ContextGap("no_results", "No relevant knowledge was found for this question."));
            return new KnowledgeContextResult(facts, inferredItems, gaps, localWarnings, false, 0);
        }

        var ordered = hits.OrderByDescending(h => h.Score).ToList();
        var total = 0;
        foreach (var hit in ordered)
        {
            var tokens = EstimateTokens(hit.Snippet);
            if (total + tokens > budgetTokens)
            {
                dropped++;
                continue;
            }

            total += tokens;
            facts.Add(new ContextItem(
                hit.Title,
                hit.Snippet,
                hit.Evidence,
                hit.KnowledgeVersion,
                hit.Strategies,
                hit.GraphRelation));
        }

        foreach (var item in inferred.OrderBy(i => i.GeneratedAt))
        {
            var tokens = EstimateTokens(item.Summary);
            if (total + tokens > budgetTokens)
            {
                dropped++;
                continue;
            }

            total += tokens;
            inferredItems.Add(new InferredItem(
                item.SubjectKind.ToString(),
                item.Summary,
                item.Evidence[0],
                item.KnowledgeVersion,
                item.Origin,
                item.Status,
                item.Model,
                item.SubjectKind,
                item.SubjectSymbolId));
        }

        var truncated = dropped > 0;
        if (truncated)
        {
            localWarnings.Add($"Context truncated: dropped {dropped} lower-ranked items to fit the token budget.");
        }

        return new KnowledgeContextResult(facts, inferredItems, gaps, localWarnings, truncated, total);
    }

    private static int EstimateTokens(string text) =>
        Math.Max(1, (text.Length + RetrievalLimits.CharsPerToken - 1) / RetrievalLimits.CharsPerToken);
}

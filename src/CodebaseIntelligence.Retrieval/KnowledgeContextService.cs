using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Retrieval;

internal sealed class KnowledgeContextService(
    HybridRetriever retriever,
    IInterpretationStore interpretationStore,
    IRepositoryService repositories) : IKnowledgeContextService
{
    public async Task<ServiceResult<KnowledgeContextResult>> GetAsync(WorkspaceId ws, KnowledgeContextRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.Question))
        {
            return new ServiceResult<KnowledgeContextResult>(ServiceOutcome.Invalid, null, "Question is required.");
        }

        if (req.Repository is { } repoId)
        {
            var repo = await repositories.GetAsync(ws, repoId, ct);
            if (repo.Outcome == ServiceOutcome.NotFound)
            {
                return new ServiceResult<KnowledgeContextResult>(ServiceOutcome.NotFound, null, repo.Error);
            }
        }

        var budget = req.TokenBudget ?? RetrievalLimits.DefaultTokenBudget;
        budget = Math.Clamp(budget, 1, RetrievalLimits.MaxTokenBudget);
        var scope = new ChunkScope(req.Repository, req.Kind, req.Language);
        var max = RetrievalLimits.DefaultMaxResults;
        var (hits, warnings) = await retriever.RetrieveAsync(ws, req.Question, scope, max, RetrievalLimits.DefaultGraphDepth, ct);
        var interpretations = await interpretationStore.ListAsync(ws, req.Repository, null, req.IncludeProposed, ct);
        var result = ContextBuilder.Build(hits, interpretations, budget, warnings);
        return new ServiceResult<KnowledgeContextResult>(ServiceOutcome.Ok, result, null);
    }
}

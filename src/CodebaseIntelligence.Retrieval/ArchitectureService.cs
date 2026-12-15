using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Retrieval;

internal sealed class ArchitectureService(
    IKnowledgeReader knowledgeReader,
    IRelationshipReader relationshipReader,
    IInterpretationStore interpretationStore,
    IRepositoryService repositories) : IArchitectureService
{
    public async Task<ServiceResult<ArchitectureResult>> GetAsync(WorkspaceId ws, ArchitectureRequest req, CancellationToken ct)
    {
        if (req.Repository is { } repoId)
        {
            var repo = await repositories.GetAsync(ws, repoId, ct);
            if (repo.Outcome == ServiceOutcome.NotFound)
            {
                return new ServiceResult<ArchitectureResult>(ServiceOutcome.NotFound, null, repo.Error);
            }
        }

        var filter = new SymbolFilter(req.Repository, SymbolKind.Module, null);
        var projects = await knowledgeReader.FindByNameAsync(ws, null, null, filter with { Kind = SymbolKind.Project }, null, RetrievalLimits.MaxArchitectureModules + 1, ct);
        var modules = await knowledgeReader.FindByNameAsync(ws, null, null, filter with { Kind = SymbolKind.Module }, null, RetrievalLimits.MaxArchitectureModules + 1, ct);
        var all = projects.Concat(modules).Take(RetrievalLimits.MaxArchitectureModules + 1).ToList();
        var truncated = all.Count > RetrievalLimits.MaxArchitectureModules;
        if (truncated)
        {
            all = all.Take(RetrievalLimits.MaxArchitectureModules).ToList();
        }

        var interpretations = await interpretationStore.ListAsync(ws, req.Repository, null, req.IncludeProposed, ct);
        var bySymbol = interpretations
            .Where(i => i.SubjectSymbolId is not null)
            .GroupBy(i => i.SubjectSymbolId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.GeneratedAt).First());

        var moduleInfos = new List<ModuleInfo>();
        var gaps = new List<ContextGap>();
        foreach (var row in all)
        {
            string? summary = null;
            InterpretationStatus? status = null;
            string? model = null;
            if (bySymbol.TryGetValue(row.Id, out var interp))
            {
                summary = interp.Summary;
                status = interp.Status;
                model = interp.Model;
            }
            else
            {
                gaps.Add(new ContextGap("missing_summary", $"No summary for module {row.QualifiedName}."));
            }

            moduleInfos.Add(new ModuleInfo(row.Id, row.Name, row.QualifiedName, row.RepositoryId, summary, status, model));
        }

        var ids = all.Select(m => m.Id).ToHashSet();
        var edges = new List<ModuleEdge>();
        if (ids.Count > 0)
        {
            var raw = await relationshipReader.OutgoingAsync(ws, ids, 2000, ct);
            foreach (var e in raw)
            {
                if (e.Type is not (RelationshipType.DependsOn or RelationshipType.Imports))
                {
                    continue;
                }

                if (e.TargetSymbolId is { } target && ids.Contains(target))
                {
                    edges.Add(new ModuleEdge(e.SourceId, target, e.Type));
                }
            }
        }

        var warnings = new List<string>();
        if (truncated)
        {
            warnings.Add($"Module list truncated at {RetrievalLimits.MaxArchitectureModules} modules.");
        }

        var result = new ArchitectureResult(moduleInfos, edges, gaps, warnings, truncated);
        return new ServiceResult<ArchitectureResult>(ServiceOutcome.Ok, result, null);
    }
}

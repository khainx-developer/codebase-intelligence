using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Application.Abstractions.Knowledge;

public sealed record SummaryInput(
    WorkspaceId WorkspaceId,
    RepositoryId RepositoryId,
    long KnowledgeVersion,
    string CommitSha,
    IReadOnlyList<ChunkableSymbol> Symbols,
    IReadOnlyList<ChunkableFile> Files);

public sealed record SummaryDraft(
    InterpretationSubjectKind Kind,
    SymbolId? Subject,
    string Model,
    string PromptId,
    string PromptVersion,
    string InputHash,
    string Summary,
    string DetailsJson,
    IReadOnlyList<EvidenceRef> Evidence);

public interface ISummaryGenerator
{
    Task<IReadOnlyList<SummaryDraft>> GenerateAsync(SummaryInput input, CancellationToken ct);
}

using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Retrieval;

namespace CodebaseIntelligence.UnitTests.Retrieval;

public sealed class ArchitectureServiceTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly RepositoryId Repo = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

    [Fact]
    public async Task Module_list_is_capped_with_truncation_flag_and_warning()
    {
        var projects = Enumerable.Range(0, RetrievalLimits.MaxArchitectureModules + 1)
            .Select(i => Row(SymbolKind.Project, $"Proj{i}"))
            .ToList();
        var service = Service(new FakeReader(projects, []), []);

        var result = await service.GetAsync(Workspace, new ArchitectureRequest(null, false), CancellationToken.None);

        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        Assert.True(result.Value!.Truncated);
        Assert.Equal(RetrievalLimits.MaxArchitectureModules, result.Value.Modules.Count);
        Assert.Contains(result.Value.Warnings, w => w.Contains("truncated", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Module_without_summary_is_listed_and_reported_as_gap()
    {
        var module = Row(SymbolKind.Module, "Payments.Core");
        var service = Service(new FakeReader([], [module]), []);

        var result = await service.GetAsync(Workspace, new ArchitectureRequest(null, false), CancellationToken.None);

        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        Assert.False(result.Value!.Truncated);
        var listed = Assert.Single(result.Value.Modules);
        Assert.Null(listed.Summary);
        Assert.Contains(result.Value.Gaps, g => g.Code == "missing_summary" && g.Message.Contains("Payments.Core", StringComparison.Ordinal));
    }

    private static ArchitectureService Service(FakeReader reader, IReadOnlyList<AiInterpretation> interpretations) =>
        new(reader, new FakeRelationships(), new FakeInterpretations(interpretations), new FakeRepositories());

    private static SymbolRow Row(SymbolKind kind, string name) =>
        new(new SymbolId(Guid.NewGuid()), name, name, kind, SourceLanguage.CSharp, Repo, new FileId(Guid.NewGuid()), name + ".csproj", "sha", 1, 1);

    private sealed class FakeReader(IReadOnlyList<SymbolRow> projects, IReadOnlyList<SymbolRow> modules) : IKnowledgeReader
    {
        public Task<IReadOnlyList<SymbolRow>> FindByNameAsync(WorkspaceId ws, string? name, string? qualifiedName, SymbolFilter filter, SymbolSortKey? after, int take, CancellationToken ct)
        {
            var source = filter.Kind == SymbolKind.Project ? projects : modules;
            return Task.FromResult<IReadOnlyList<SymbolRow>>(source.Take(take).ToList());
        }

        public Task<IReadOnlyList<RankedSymbolRow>> SearchAsync(WorkspaceId ws, string tsQuery, SymbolFilter filter, RankKey? after, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FileRow>> FindFilesAsync(WorkspaceId ws, string? tsQuery, FileFilter filter, FileSortKey? after, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<SymbolDetailRow?> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<SymbolHit>> FindExactAsync(WorkspaceId ws, ChunkScope scope, string identifier, int limit, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<SymbolHit>> SearchSymbolsAnyTermAsync(WorkspaceId ws, ChunkScope scope, string orQuery, int limit, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeRelationships : IRelationshipReader
    {
        public Task<IReadOnlyList<EdgeRow>> OutgoingAsync(WorkspaceId ws, IReadOnlyCollection<SymbolId> sources, int take, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<EdgeRow>>([]);
    }

    private sealed class FakeInterpretations(IReadOnlyList<AiInterpretation> rows) : IInterpretationStore
    {
        public Task<bool> UpsertAsync(AiInterpretation row, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<AiInterpretation>> ListAsync(WorkspaceId ws, RepositoryId? repo, InterpretationSubjectKind? kind, bool includeProposed, CancellationToken ct) =>
            Task.FromResult(rows);
    }

    private sealed class FakeRepositories : IRepositoryService
    {
        public Task<ServiceResult<RepositoryDto>> RegisterAsync(WorkspaceId workspace, string name, string location, string defaultBranch, CancellationToken ct) => throw new NotSupportedException();
        public Task<ServiceResult<RepositoryDto>> GetAsync(WorkspaceId workspace, RepositoryId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<ServiceResult<Page<RepositorySummaryDto>>> ListAsync(WorkspaceId workspace, CancellationToken ct) => throw new NotSupportedException();
    }
}

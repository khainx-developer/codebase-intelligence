using System.Reflection;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Mcp;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.UnitTests.Mcp;

public sealed class KnowledgeToolsDelegationTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));

    [Fact]
    public async Task Each_tool_delegates_to_application_with_workspace_scope()
    {
        var query = new FakeQuery();
        var repos = new FakeRepositories();
        var tools = CreateTools(query, repos, WorkspaceCaller());
        _ = await tools.ListRepositories(CancellationToken.None);
        _ = await tools.SearchCode("customer", repositoryId: repos.StoredId.Value.ToString(), cancellationToken: CancellationToken.None);
        _ = await tools.GetSymbol(query.StoredSymbolId.Value.ToString(), CancellationToken.None);
        _ = await tools.GetDependencies(query.StoredSymbolId.Value.ToString(), cancellationToken: CancellationToken.None);

        Assert.Equal(Workspace, repos.LastWorkspace);
        Assert.Equal(Workspace, query.LastWorkspace);
        Assert.NotNull(query.LastFilter);
        Assert.NotNull(query.LastPage);
    }

    [Fact]
    public async Task Invalid_ids_do_not_call_services()
    {
        var query = new FakeQuery();
        var repos = new FakeRepositories();
        var tools = CreateTools(query, repos, WorkspaceCaller());
        _ = await tools.GetSymbol("not-a-guid", CancellationToken.None);
        _ = await tools.SearchCode("x", repositoryId: "bad", cancellationToken: CancellationToken.None);
        _ = await tools.SearchCode("x", kind: "NotAKind", cancellationToken: CancellationToken.None);
        Assert.False(query.WasCalled);
        Assert.False(repos.WasCalled);
    }

    [Fact]
    public async Task Non_workspace_caller_returns_error_without_service()
    {
        var query = new FakeQuery();
        var repos = new FakeRepositories();
        var tools = CreateTools(query, repos, new FixedCaller(new CallerIdentity(ApiKeyKind.Admin, null, null)));
        var result = await tools.ListRepositories(CancellationToken.None);
        Assert.True(result.IsError);
        Assert.False(repos.WasCalled);
    }

    [Fact]
    public void Tool_dependencies_and_parameters_match_plan()
    {
        var ctor = typeof(KnowledgeTools).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
        var paramTypes = ctor.GetParameters().Select(p => p.ParameterType).ToHashSet();
        Assert.Contains(typeof(IKnowledgeQueryService), paramTypes);
        Assert.Contains(typeof(IRepositoryService), paramTypes);
        Assert.Contains(typeof(ICallerContext), paramTypes);
        Assert.Contains(typeof(ToolOutcomeRecorder), paramTypes);
        Assert.Equal(4, paramTypes.Count);

        foreach (var method in typeof(KnowledgeTools).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public))
        {
            if (method.GetCustomAttribute<ModelContextProtocol.Server.McpServerToolAttribute>() is null)
            {
                continue;
            }

            Assert.DoesNotContain(method.GetParameters(), p => p.Name!.Contains("workspace", StringComparison.OrdinalIgnoreCase));
        }
    }

    private static KnowledgeTools CreateTools(FakeQuery query, FakeRepositories repos, ICallerContext caller)
    {
        return new KnowledgeTools(caller, repos, query, new ToolOutcomeRecorder());
    }

    private static FixedCaller WorkspaceCaller() =>
        new(new CallerIdentity(ApiKeyKind.Workspace, Workspace, new ApiKeyId(Guid.NewGuid())));

    private sealed class FixedCaller(CallerIdentity identity) : ICallerContext
    {
        public CallerIdentity? Current => identity;
    }

    private sealed class FakeQuery : IKnowledgeQueryService
    {
        public SymbolId StoredSymbolId { get; } = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
        public WorkspaceId? LastWorkspace { get; private set; }
        public SymbolFilter? LastFilter { get; private set; }
        public PageRequest? LastPage { get; private set; }
        public bool WasCalled { get; private set; }

        public Task<ServiceResult<Page<SymbolDto>>> FindSymbolsAsync(WorkspaceId ws, string? name, string? qualifiedName, SymbolFilter filter, PageRequest page, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<ServiceResult<Page<SymbolDto>>> SearchSymbolsAsync(WorkspaceId ws, string query, SymbolFilter filter, PageRequest page, CancellationToken ct)
        {
            WasCalled = true;
            LastWorkspace = ws;
            LastFilter = filter;
            LastPage = page;
            return Task.FromResult(new ServiceResult<Page<SymbolDto>>(ServiceOutcome.Ok, new Page<SymbolDto>([], null, false, []), null));
        }

        public Task<ServiceResult<Page<FileDto>>> FindFilesAsync(WorkspaceId ws, string? query, FileFilter filter, PageRequest page, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<ServiceResult<SymbolDetailDto>> GetSymbolAsync(WorkspaceId ws, SymbolId id, CancellationToken ct)
        {
            WasCalled = true;
            LastWorkspace = ws;
            return Task.FromResult(new ServiceResult<SymbolDetailDto>(ServiceOutcome.NotFound, null, null));
        }

        public Task<ServiceResult<Page<DependencyEdgeDto>>> GetDependenciesAsync(WorkspaceId ws, SymbolId id, int? depth, PageRequest page, CancellationToken ct)
        {
            WasCalled = true;
            LastWorkspace = ws;
            LastPage = page;
            return Task.FromResult(new ServiceResult<Page<DependencyEdgeDto>>(ServiceOutcome.NotFound, null, null));
        }
    }

    private sealed class FakeRepositories : IRepositoryService
    {
        public RepositoryId StoredId { get; } = new(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"));
        public WorkspaceId? LastWorkspace { get; private set; }
        public bool WasCalled { get; private set; }

        public Task<ServiceResult<RepositoryDto>> RegisterAsync(WorkspaceId workspace, string name, string location, string defaultBranch, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<ServiceResult<RepositoryDto>> GetAsync(WorkspaceId workspace, RepositoryId id, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<ServiceResult<Page<RepositorySummaryDto>>> ListAsync(WorkspaceId workspace, CancellationToken ct)
        {
            WasCalled = true;
            LastWorkspace = workspace;
            return Task.FromResult(new ServiceResult<Page<RepositorySummaryDto>>(ServiceOutcome.Ok, new Page<RepositorySummaryDto>([], null, false, []), null));
        }
    }
}

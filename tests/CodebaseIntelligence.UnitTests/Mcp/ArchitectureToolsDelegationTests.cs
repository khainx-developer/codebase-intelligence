using System.Reflection;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Mcp;

namespace CodebaseIntelligence.UnitTests.Mcp;

public sealed class ArchitectureToolsDelegationTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));

    [Fact]
    public async Task GetKnowledgeContext_delegates_with_workspace_and_request()
    {
        var context = new FakeContext();
        var architecture = new FakeArchitecture();
        var tools = CreateTools(context, architecture, WorkspaceCaller());
        _ = await tools.GetKnowledgeContext("how does auth work", tokenBudget: 1500, includeProposed: true, cancellationToken: CancellationToken.None);

        Assert.Equal(Workspace, context.LastWorkspace);
        Assert.Equal("how does auth work", context.LastRequest?.Question);
        Assert.Equal(1500, context.LastRequest?.TokenBudget);
        Assert.True(context.LastRequest?.IncludeProposed);
    }

    [Fact]
    public async Task GetArchitecture_delegates_with_repository_filter()
    {
        var repo = new RepositoryId(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"));
        var context = new FakeContext();
        var architecture = new FakeArchitecture();
        var tools = CreateTools(context, architecture, WorkspaceCaller());
        _ = await tools.GetArchitecture(repositoryId: repo.Value.ToString(), includeProposed: false, cancellationToken: CancellationToken.None);

        Assert.Equal(Workspace, architecture.LastWorkspace);
        Assert.Equal(repo, architecture.LastRequest?.Repository);
        Assert.False(architecture.LastRequest?.IncludeProposed);
    }

    [Fact]
    public async Task Invalid_repository_id_does_not_call_services()
    {
        var context = new FakeContext();
        var architecture = new FakeArchitecture();
        var tools = CreateTools(context, architecture, WorkspaceCaller());
        _ = await tools.GetKnowledgeContext("x", repositoryId: "not-a-guid", cancellationToken: CancellationToken.None);
        Assert.False(context.WasCalled);
        Assert.False(architecture.WasCalled);
    }

    [Fact]
    public void Constructor_dependencies_match_plan()
    {
        var ctor = typeof(ArchitectureTools).GetConstructors(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Single();
        var paramTypes = ctor.GetParameters().Select(p => p.ParameterType).ToHashSet();
        Assert.Contains(typeof(IKnowledgeContextService), paramTypes);
        Assert.Contains(typeof(IArchitectureService), paramTypes);
        Assert.Contains(typeof(ICallerContext), paramTypes);
        Assert.Equal(4, paramTypes.Count);
    }

    private static ArchitectureTools CreateTools(FakeContext context, FakeArchitecture architecture, ICallerContext caller) =>
        new(caller, context, architecture, new ToolOutcomeRecorder());

    private static FixedCaller WorkspaceCaller() =>
        new(new CallerIdentity(ApiKeyKind.Workspace, Workspace, new ApiKeyId(Guid.NewGuid())));

    private sealed class FixedCaller(CallerIdentity identity) : ICallerContext
    {
        public CallerIdentity? Current => identity;
    }

    private sealed class FakeContext : IKnowledgeContextService
    {
        public WorkspaceId? LastWorkspace { get; private set; }
        public KnowledgeContextRequest? LastRequest { get; private set; }
        public bool WasCalled { get; private set; }

        public Task<ServiceResult<KnowledgeContextResult>> GetAsync(WorkspaceId ws, KnowledgeContextRequest req, CancellationToken ct)
        {
            WasCalled = true;
            LastWorkspace = ws;
            LastRequest = req;
            return Task.FromResult(new ServiceResult<KnowledgeContextResult>(
                ServiceOutcome.Ok,
                new KnowledgeContextResult([], [], [], [], false, 0),
                null));
        }
    }

    private sealed class FakeArchitecture : IArchitectureService
    {
        public WorkspaceId? LastWorkspace { get; private set; }
        public ArchitectureRequest? LastRequest { get; private set; }
        public bool WasCalled { get; private set; }

        public Task<ServiceResult<ArchitectureResult>> GetAsync(WorkspaceId ws, ArchitectureRequest req, CancellationToken ct)
        {
            WasCalled = true;
            LastWorkspace = ws;
            LastRequest = req;
            return Task.FromResult(new ServiceResult<ArchitectureResult>(
                ServiceOutcome.Ok,
                new ArchitectureResult([], [], [], [], false),
                null));
        }
    }
}

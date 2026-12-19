using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Mcp;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.UnitTests.Mcp;

public sealed class RequirementToolsDelegationTests
{
    private static readonly WorkspaceId WorkspaceA = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly WorkspaceId WorkspaceB = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

    [Fact]
    public async Task Each_tool_makes_one_service_call_with_workspace_and_parsed_arguments()
    {
        var service = new FakeRequirements();
        var tools = CreateTools(service, WorkspaceCaller(WorkspaceA));

        _ = await tools.SearchRequirements("login", 5, "cur", "PROJ", "Done", CancellationToken.None);
        Assert.Equal(1, service.Calls);
        Assert.Equal(WorkspaceA, service.LastWorkspace);
        Assert.Equal("login", service.LastQuery);
        Assert.Equal(new RequirementFilter("PROJ", "Done"), service.LastFilter);
        Assert.Equal(new PageRequest(5, "cur"), service.LastPage);

        _ = await tools.GetIssueContext("PROJ-1", true, CancellationToken.None);
        Assert.Equal(2, service.Calls);
        Assert.Equal(WorkspaceA, service.LastWorkspace);
        Assert.Equal("PROJ-1", service.LastKey);
        Assert.True(service.LastIncludeComments);

        _ = await tools.GetRelatedIssues("PROJ-2", 7, "next", CancellationToken.None);
        Assert.Equal(3, service.Calls);
        Assert.Equal(WorkspaceA, service.LastWorkspace);
        Assert.Equal("PROJ-2", service.LastKey);
        Assert.Equal(new PageRequest(7, "next"), service.LastPage);
    }

    [Fact]
    public async Task Issue_context_defaults_to_no_comments()
    {
        var service = new FakeRequirements();
        var tools = CreateTools(service, WorkspaceCaller(WorkspaceA));
        _ = await tools.GetIssueContext("PROJ-1", cancellationToken: CancellationToken.None);
        Assert.False(service.LastIncludeComments);
    }

    [Fact]
    public async Task Issue_owned_by_another_workspace_gives_same_result_as_missing_issue()
    {
        var service = new FakeRequirements { OwnerWorkspace = WorkspaceB, OwnedKey = "PROJ-9" };
        var tools = CreateTools(service, WorkspaceCaller(WorkspaceA));

        var foreign = await tools.GetIssueContext("PROJ-9", cancellationToken: CancellationToken.None);
        var missing = await tools.GetIssueContext("PROJ-404", cancellationToken: CancellationToken.None);
        var foreignRelated = await tools.GetRelatedIssues("PROJ-9", cancellationToken: CancellationToken.None);

        Assert.True(foreign.IsError);
        Assert.Equal(Text(missing), Text(foreign));
        Assert.Equal(ToolResultMapper.NotFoundMessage, Text(foreign));
        Assert.Equal(ToolResultMapper.NotFoundMessage, Text(foreignRelated));
    }

    [Fact]
    public async Task Callers_without_a_workspace_key_are_rejected_before_any_service_call()
    {
        var service = new FakeRequirements();
        var callers = new ICallerContext[]
        {
            new FixedCaller(null),
            new FixedCaller(new CallerIdentity(ApiKeyKind.Admin, null, null)),
            new FixedCaller(new CallerIdentity(ApiKeyKind.Admin, WorkspaceA, new ApiKeyId(Guid.NewGuid()))),
            new FixedCaller(new CallerIdentity(ApiKeyKind.Workspace, WorkspaceA, null)),
        };

        foreach (var caller in callers)
        {
            var tools = CreateTools(service, caller);
            Assert.True((await tools.SearchRequirements("x", cancellationToken: CancellationToken.None)).IsError);
            Assert.True((await tools.GetIssueContext("PROJ-1", cancellationToken: CancellationToken.None)).IsError);
            Assert.True((await tools.GetRelatedIssues("PROJ-1", cancellationToken: CancellationToken.None)).IsError);
        }

        Assert.Equal(0, service.Calls);
    }

    private static string Text(CallToolResult result) => ((TextContentBlock)result.Content.Single()).Text;

    private static RequirementTools CreateTools(FakeRequirements service, ICallerContext caller) =>
        new(caller, service, new ToolOutcomeRecorder());

    private static FixedCaller WorkspaceCaller(WorkspaceId workspace) =>
        new(new CallerIdentity(ApiKeyKind.Workspace, workspace, new ApiKeyId(Guid.NewGuid())));

    private sealed class FixedCaller(CallerIdentity? identity) : ICallerContext
    {
        public CallerIdentity? Current => identity;
    }

    private sealed class FakeRequirements : IRequirementService
    {
        public int Calls { get; private set; }
        public WorkspaceId? LastWorkspace { get; private set; }
        public string? LastQuery { get; private set; }
        public RequirementFilter? LastFilter { get; private set; }
        public PageRequest? LastPage { get; private set; }
        public string? LastKey { get; private set; }
        public bool LastIncludeComments { get; private set; }
        public WorkspaceId? OwnerWorkspace { get; init; }
        public string? OwnedKey { get; init; }

        public Task<ServiceResult<Page<RequirementHit>>> SearchRequirementsAsync(WorkspaceId ws, string query, RequirementFilter filter, PageRequest page, CancellationToken ct)
        {
            Record(ws);
            LastQuery = query;
            LastFilter = filter;
            LastPage = page;
            return Task.FromResult(new ServiceResult<Page<RequirementHit>>(ServiceOutcome.Ok, new Page<RequirementHit>([], null, false, []), null));
        }

        public Task<ServiceResult<IssueContext>> GetIssueContextAsync(WorkspaceId ws, string issueKey, bool includeComments, CancellationToken ct)
        {
            Record(ws);
            LastKey = issueKey;
            LastIncludeComments = includeComments;
            var outcome = OwnerWorkspace == ws && OwnedKey == issueKey ? ServiceOutcome.Ok : ServiceOutcome.NotFound;
            return Task.FromResult(new ServiceResult<IssueContext>(outcome, null, null));
        }

        public Task<ServiceResult<Page<RelatedIssue>>> GetRelatedIssuesAsync(WorkspaceId ws, string issueKey, PageRequest page, CancellationToken ct)
        {
            Record(ws);
            LastKey = issueKey;
            LastPage = page;
            var outcome = OwnerWorkspace == ws && OwnedKey == issueKey ? ServiceOutcome.Ok : ServiceOutcome.NotFound;
            return Task.FromResult(new ServiceResult<Page<RelatedIssue>>(outcome, null, null));
        }

        private void Record(WorkspaceId ws)
        {
            Calls++;
            LastWorkspace = ws;
        }
    }
}

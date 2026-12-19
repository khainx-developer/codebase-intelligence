using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Documentation;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Mcp;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.UnitTests.Mcp;

public sealed class DocumentationToolsDelegationTests
{
    private static readonly WorkspaceId WorkspaceA = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly Guid RepoGuid = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid DocGuid = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    private static readonly Guid SectionGuid = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    [Fact]
    public async Task Each_tool_makes_one_service_call_with_workspace_and_parsed_arguments()
    {
        var service = new FakeDocumentation();
        var tools = CreateTools(service, WorkspaceCaller());

        _ = await tools.SearchDocumentation("setup", 3, "cur", RepoGuid.ToString(), CancellationToken.None);
        Assert.Equal(1, service.Calls);
        Assert.Equal(WorkspaceA, service.LastWorkspace);
        Assert.Equal("setup", service.LastQuery);
        Assert.Equal(new RepositoryId(RepoGuid), service.LastRepository);
        Assert.Equal(new PageRequest(3, "cur"), service.LastPage);

        _ = await tools.GetDocumentSection(DocGuid.ToString(), SectionGuid.ToString(), cancellationToken: CancellationToken.None);
        Assert.Equal(2, service.Calls);
        Assert.Equal(WorkspaceA, service.LastWorkspace);
        Assert.Equal(new DocumentId(DocGuid), service.LastDocument);
        Assert.Equal(new SectionId(SectionGuid), service.LastSection);
        Assert.Null(service.LastHeadingPath);

        _ = await tools.GetDocumentSection(DocGuid.ToString(), headingPath: "Intro > Setup", cancellationToken: CancellationToken.None);
        Assert.Equal(3, service.Calls);
        Assert.Null(service.LastSection);
        Assert.Equal("Intro > Setup", service.LastHeadingPath);
    }

    [Fact]
    public async Task Search_without_repository_passes_no_filter()
    {
        var service = new FakeDocumentation();
        var tools = CreateTools(service, WorkspaceCaller());
        _ = await tools.SearchDocumentation("x", cancellationToken: CancellationToken.None);
        Assert.Null(service.LastRepository);
    }

    [Fact]
    public async Task Document_owned_by_another_workspace_gives_same_result_as_missing_document()
    {
        var service = new FakeDocumentation { OwnerWorkspace = new WorkspaceId(Guid.NewGuid()), OwnedDocument = new DocumentId(DocGuid) };
        var tools = CreateTools(service, WorkspaceCaller());

        var foreign = await tools.GetDocumentSection(DocGuid.ToString(), SectionGuid.ToString(), cancellationToken: CancellationToken.None);
        var missing = await tools.GetDocumentSection(Guid.NewGuid().ToString(), SectionGuid.ToString(), cancellationToken: CancellationToken.None);

        Assert.True(foreign.IsError);
        Assert.Equal(Text(missing), Text(foreign));
        Assert.Equal(ToolResultMapper.NotFoundMessage, Text(foreign));
    }

    [Fact]
    public async Task Callers_without_a_workspace_key_are_rejected_before_any_service_call()
    {
        var service = new FakeDocumentation();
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
            Assert.True((await tools.SearchDocumentation("x", cancellationToken: CancellationToken.None)).IsError);
            Assert.True((await tools.GetDocumentSection(DocGuid.ToString(), SectionGuid.ToString(), cancellationToken: CancellationToken.None)).IsError);
        }

        Assert.Equal(0, service.Calls);
    }

    [Fact]
    public async Task Bad_guids_return_invalid_without_calling_the_service()
    {
        var service = new FakeDocumentation();
        var tools = CreateTools(service, WorkspaceCaller());

        var badRepo = await tools.SearchDocumentation("x", repositoryId: "nope", cancellationToken: CancellationToken.None);
        var badDoc = await tools.GetDocumentSection("nope", SectionGuid.ToString(), cancellationToken: CancellationToken.None);
        var missingDoc = await tools.GetDocumentSection("", SectionGuid.ToString(), cancellationToken: CancellationToken.None);
        var badSection = await tools.GetDocumentSection(DocGuid.ToString(), "nope", cancellationToken: CancellationToken.None);

        Assert.Equal("repositoryId must be a GUID.", Text(badRepo));
        Assert.Equal("documentId must be a GUID.", Text(badDoc));
        Assert.Equal("documentId must be a GUID.", Text(missingDoc));
        Assert.Equal("sectionId must be a GUID.", Text(badSection));
        Assert.All(new[] { badRepo, badDoc, missingDoc, badSection }, r => Assert.True(r.IsError));
        Assert.Equal(0, service.Calls);
    }

    private static string Text(CallToolResult result) => ((TextContentBlock)result.Content.Single()).Text;

    private static DocumentationTools CreateTools(FakeDocumentation service, ICallerContext caller) =>
        new(caller, service, new ToolOutcomeRecorder());

    private static FixedCaller WorkspaceCaller() =>
        new(new CallerIdentity(ApiKeyKind.Workspace, WorkspaceA, new ApiKeyId(Guid.NewGuid())));

    private sealed class FixedCaller(CallerIdentity? identity) : ICallerContext
    {
        public CallerIdentity? Current => identity;
    }

    private sealed class FakeDocumentation : IDocumentationService
    {
        public int Calls { get; private set; }
        public WorkspaceId? LastWorkspace { get; private set; }
        public string? LastQuery { get; private set; }
        public RepositoryId? LastRepository { get; private set; }
        public PageRequest? LastPage { get; private set; }
        public DocumentId? LastDocument { get; private set; }
        public SectionId? LastSection { get; private set; }
        public string? LastHeadingPath { get; private set; }
        public WorkspaceId? OwnerWorkspace { get; init; }
        public DocumentId? OwnedDocument { get; init; }

        public Task<ServiceResult<Page<DocumentationHit>>> SearchDocumentationAsync(WorkspaceId ws, string query, RepositoryId? repository, PageRequest page, CancellationToken ct)
        {
            Calls++;
            LastWorkspace = ws;
            LastQuery = query;
            LastRepository = repository;
            LastPage = page;
            return Task.FromResult(new ServiceResult<Page<DocumentationHit>>(ServiceOutcome.Ok, new Page<DocumentationHit>([], null, false, []), null));
        }

        public Task<ServiceResult<DocumentSectionView>> GetDocumentSectionAsync(WorkspaceId ws, DocumentId document, SectionId? section, string? headingPath, CancellationToken ct)
        {
            Calls++;
            LastWorkspace = ws;
            LastDocument = document;
            LastSection = section;
            LastHeadingPath = headingPath;
            var outcome = OwnerWorkspace == ws && OwnedDocument == document ? ServiceOutcome.Ok : ServiceOutcome.NotFound;
            return Task.FromResult(new ServiceResult<DocumentSectionView>(outcome, null, null));
        }
    }
}

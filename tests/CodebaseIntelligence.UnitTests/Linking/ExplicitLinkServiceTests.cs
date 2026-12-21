using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Application.Linking;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class ExplicitLinkServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly RepositoryId Repository = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));

    private sealed class FakeLinkStore : ILinkStore
    {
        public HashSet<string> KnownProjects { get; } = ["PAY"];
        public HashSet<string> Issues { get; } = [];
        public Dictionary<string, Guid> Files { get; } = [];
        public Dictionary<string, LinkDocumentInfo> Documents { get; } = [];
        public List<LinkRecord> Saved { get; } = [];
        public int SaveCalls { get; private set; }
        public List<CandidateLinkRecord> Candidates { get; } = [];
        public List<SourceChunkText> Chunks { get; } = [];
        public List<CandidateLinkRow> CandidateRows { get; } = [];

        public Task<IReadOnlySet<string>> GetKnownProjectKeysAsync(WorkspaceId workspace, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<string>>(KnownProjects);

        public Task<IReadOnlySet<string>> GetExistingIssueKeysAsync(WorkspaceId workspace, IReadOnlyCollection<string> keys, CancellationToken ct) =>
            Task.FromResult<IReadOnlySet<string>>(keys.Where(Issues.Contains).ToHashSet(StringComparer.Ordinal));

        public Task<IReadOnlyDictionary<string, Guid>> GetIndexedFilesAsync(
            WorkspaceId workspace, RepositoryId repository, IReadOnlyCollection<string> paths, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, Guid>>(paths.Where(Files.ContainsKey).ToDictionary(p => p, p => Files[p]));

        public Dictionary<string, List<string>> TypeSymbols { get; } = [];

        public Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> GetTypeSymbolFilePathsAsync(
            WorkspaceId workspace, RepositoryId repository, IReadOnlyCollection<string> names, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, IReadOnlyList<string>>>(
                names.Where(TypeSymbols.ContainsKey).ToDictionary(n => n, n => (IReadOnlyList<string>)TypeSymbols[n], StringComparer.Ordinal));

        public Task<LinkDocumentInfo?> GetDocumentAsync(WorkspaceId workspace, RepositoryId repository, string sourcePath, CancellationToken ct) =>
            Task.FromResult(Documents.GetValueOrDefault(sourcePath));

        public Task<int> SaveLinksAsync(WorkspaceId workspace, IReadOnlyList<LinkRecord> links, CancellationToken ct)
        {
            SaveCalls++;
            Saved.AddRange(links);
            return Task.FromResult(links.Count);
        }

        public Task<int> SaveCandidatesAsync(WorkspaceId workspace, IReadOnlyList<CandidateLinkRecord> candidates, CancellationToken ct)
        {
            Candidates.AddRange(candidates);
            return Task.FromResult(candidates.Count);
        }

        public Task<IReadOnlyList<SourceChunkText>> GetCurrentSourceChunksAsync(WorkspaceId workspace, RepositoryId repository, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<SourceChunkText>>(Chunks);

        public Task<IReadOnlyList<CandidateLinkRow>> GetCandidateLinksAsync(WorkspaceId workspace, string issueKey, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<CandidateLinkRow>>(CandidateRows);
    }

    private static GitLinkInput Git(
        IReadOnlyList<CommitInput>? commits = null,
        IReadOnlyList<string>? branches = null,
        IReadOnlyList<PullRequestInput>? prs = null) =>
        new(Workspace, Repository, commits ?? [], branches ?? [], prs ?? []);

    private static readonly DocumentId DocId = DocumentId.For(Workspace, Repository, "docs/a.md");

    private static LinkDocumentInfo DocInfo(string hash, params (int Ordinal, int Level, int Start, int End)[] sections) =>
        new(DocId, 2, hash, sections.Select(s => new LinkSectionInfo(SectionId.For(DocId, s.Ordinal), s.Level, s.Start, s.End)).ToList());

    private static DocumentLinkInput DocText(string text, string hash = "h1") => new("docs/a.md", text, hash);

    [Fact]
    public async Task Commit_message_yields_one_MentionsIssue_with_repo_sha_key_evidence()
    {
        var store = new FakeLinkStore();
        var result = await new ExplicitLinkService(store).LinkGitAsync(
            Git(commits: [new CommitInput("abc123", "PAY-123 fix rounding")]), Ct);

        var link = Assert.Single(store.Saved);
        Assert.Equal(RelationshipType.MentionsIssue, link.Type);
        Assert.Equal(EntityKind.Commit, link.SourceKind);
        Assert.Equal(LinkSourceIds.ForCommit(Repository.ToString(), "abc123"), link.SourceId);
        Assert.Equal("PAY-123", link.TargetKey);
        Assert.Equal(Repository, link.Repository);
        Assert.Equal(new LinkEvidence(Repository.ToString(), EntityKind.Commit, "abc123", null, "abc123", 1, 1, "PAY-123"), link.Evidence);
        Assert.Equal(1, result.Stored);
    }

    [Fact]
    public async Task Branch_name_feature_PAY_456_refund_links_PAY_456_with_branch_and_repo_evidence()
    {
        var store = new FakeLinkStore();
        await new ExplicitLinkService(store).LinkGitAsync(Git(branches: ["refs/heads/feature/PAY-456-refund"]), Ct);

        var link = Assert.Single(store.Saved);
        Assert.Equal("PAY-456", link.TargetKey);
        Assert.Equal(EntityKind.Branch, link.SourceKind);
        Assert.Equal(LinkSourceIds.ForBranch(Repository.ToString(), "feature/PAY-456-refund"), link.SourceId);
        Assert.Equal("feature/PAY-456-refund", link.Evidence.Reference);
        Assert.Equal(Repository.ToString(), link.Evidence.Repository);
        Assert.Null(link.Evidence.CommitSha);
    }

    [Fact]
    public async Task Pr_title_and_body_yield_two_links_with_pr_reference_evidence()
    {
        var store = new FakeLinkStore();
        await new ExplicitLinkService(store).LinkGitAsync(
            Git(prs: [new PullRequestInput(12, "Fix PAY-7", "Also closes\nPAY-8")]), Ct);

        Assert.Equal(["PAY-7", "PAY-8"], store.Saved.Select(l => l.TargetKey));
        Assert.All(store.Saved, l =>
        {
            Assert.Equal(EntityKind.PullRequest, l.SourceKind);
            Assert.Equal("#12", l.Evidence.Reference);
            Assert.Equal(Repository.ToString(), l.Evidence.Repository);
        });
        Assert.Equal([1, 3], store.Saved.Select(l => l.Evidence.StartLine));
    }

    [Fact]
    public async Task Same_key_three_times_in_one_message_yields_one_link()
    {
        var store = new FakeLinkStore();
        await new ExplicitLinkService(store).LinkGitAsync(
            Git(commits: [new CommitInput("abc", "PAY-1 first\n\nPAY-1 again PAY-1")]), Ct);

        var link = Assert.Single(store.Saved);
        Assert.Equal(1, link.Evidence.StartLine);
    }

    [Fact]
    public async Task Same_key_in_two_commits_yields_two_links()
    {
        var store = new FakeLinkStore();
        await new ExplicitLinkService(store).LinkGitAsync(
            Git(commits: [new CommitInput("a", "PAY-1"), new CommitInput("b", "PAY-1")]), Ct);

        Assert.Equal(2, store.Saved.Count);
    }

    [Fact]
    public async Task UTF_8_and_SHA_256_are_dropped_counted_as_unknown_prefixes_with_warning()
    {
        var store = new FakeLinkStore();
        var result = await new ExplicitLinkService(store).LinkGitAsync(
            Git(commits: [new CommitInput("abc", "Use UTF-8 and SHA-256 for PAY-5, also UTF-16")]), Ct);

        Assert.Equal(["PAY-5"], store.Saved.Select(l => l.TargetKey));
        Assert.Equal(2, result.UnknownProjectKeys);
        var warning = Assert.Single(result.Warnings);
        Assert.Contains("SHA", warning, StringComparison.Ordinal);
        Assert.Contains("UTF", warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Known_key_for_an_ingested_issue_resolves_and_an_unknown_issue_stays_external()
    {
        var store = new FakeLinkStore();
        store.Issues.Add("PAY-1");

        var result = await new ExplicitLinkService(store).LinkGitAsync(
            Git(commits: [new CommitInput("abc", "PAY-1 and PAY-2")]), Ct);

        var resolved = store.Saved.Single(l => l.TargetKey == "PAY-1");
        Assert.Equal(EntityKind.Issue, resolved.TargetKind);
        Assert.Equal(IssueId.For(Workspace, "PAY-1").Value, resolved.TargetId);
        var external = store.Saved.Single(l => l.TargetKey == "PAY-2");
        Assert.Null(external.TargetKind);
        Assert.Null(external.TargetId);
        Assert.Equal(1, result.ResolvedToIssue);
        Assert.Equal(1, result.UnresolvedJiraTargets);
    }

    [Fact]
    public async Task Nothing_to_store_does_not_call_the_store_save()
    {
        var store = new FakeLinkStore();
        var result = await new ExplicitLinkService(store).LinkGitAsync(Git(commits: [new CommitInput("abc", "no key here")]), Ct);

        Assert.Equal(0, store.SaveCalls);
        Assert.Equal(0, result.Stored);
    }

    [Fact]
    public async Task Section_mention_on_lines_12_to_14_links_section_to_PAY_9_with_line_range()
    {
        var store = new FakeLinkStore();
        store.Documents["docs/a.md"] = DocInfo("h1", (0, 0, 1, 11), (1, 1, 12, 14));
        var text = string.Concat(Enumerable.Repeat("filler\n", 11)) + "# Heading\n\nsee PAY-9 here\n\nmore\n";
        // The section spans lines 12 to 14: line 12 is the heading and line 14 holds the key.
        var result = await new ExplicitLinkService(store).LinkDocumentsAsync(Workspace, Repository, [DocText(text)], Ct);

        var link = Assert.Single(store.Saved);
        Assert.Equal(EntityKind.Section, link.SourceKind);
        Assert.Equal(SectionId.For(DocId, 1).Value, link.SourceId);
        Assert.Equal(2, link.SourceVersion);
        Assert.Equal(new LinkEvidence(Repository.ToString(), EntityKind.Section, "docs/a.md", 2, null, 14, 14, "PAY-9"), link.Evidence);
        Assert.Equal(1, result.Stored);
    }

    [Fact]
    public async Task Root_section_text_yields_document_sourced_link_to_PAY_10()
    {
        var store = new FakeLinkStore();
        store.Documents["docs/a.md"] = DocInfo("h1", (0, 0, 1, 3), (1, 1, 4, 5));

        await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("\nintro PAY-10\n\n# Title\nbody\n")], Ct);

        var link = Assert.Single(store.Saved);
        Assert.Equal(EntityKind.Document, link.SourceKind);
        Assert.Equal(DocId.Value, link.SourceId);
        Assert.Equal("PAY-10", link.TargetKey);
        Assert.Equal(2, link.Evidence.StartLine);
        Assert.Equal(2, link.Evidence.DocumentVersion);
        Assert.Equal("docs/a.md", link.Evidence.Reference);
    }

    [Fact]
    public async Task Existing_indexed_path_yields_MentionsFile_with_document_evidence()
    {
        var store = new FakeLinkStore();
        var fileId = Guid.Parse("33333333-3333-3333-3333-333333333333");
        store.Files["src/Orders/OrderService.cs"] = fileId;
        store.Documents["docs/a.md"] = DocInfo("h1", (0, 0, 1, 1), (1, 1, 2, 3));

        var result = await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# Orders\nSee `src/Orders/OrderService.cs`.\n")], Ct);

        var link = Assert.Single(store.Saved);
        Assert.Equal(RelationshipType.MentionsFile, link.Type);
        Assert.Equal(EntityKind.Section, link.SourceKind);
        Assert.Equal(EntityKind.File, link.TargetKind);
        Assert.Equal(fileId, link.TargetId);
        Assert.Equal("src/Orders/OrderService.cs", link.TargetKey);
        Assert.Equal(new LinkEvidence(Repository.ToString(), EntityKind.Section, "docs/a.md", 2, null, 2, 2, null), link.Evidence);
        Assert.Equal(0, result.UnresolvedPaths);
    }

    [Fact]
    public async Task Missing_path_stores_nothing_and_reports_UnresolvedPaths_1()
    {
        var store = new FakeLinkStore();
        store.Documents["docs/a.md"] = DocInfo("h1", (0, 0, 1, 1), (1, 1, 2, 3));

        var result = await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# Orders\nSee src/Orders/Missing.cs and again src/Orders/Missing.cs\n")], Ct);

        Assert.Empty(store.Saved);
        Assert.Equal(1, result.UnresolvedPaths);
        Assert.Contains(result.Warnings, w => w.Contains("src/Orders/Missing.cs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Symbol_name_and_code_comment_key_produce_no_link()
    {
        var store = new FakeLinkStore();
        store.Documents["docs/a.md"] = DocInfo("h1", (0, 0, 1, 1));

        var result = await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("Call OrderService.Cancel to cancel.\n")], Ct);

        Assert.Empty(store.Saved);
        Assert.Equal(0, result.Stored);
        Assert.Equal(0, result.UnresolvedPaths);
    }

    [Fact]
    public async Task Hash_mismatch_or_missing_document_is_skipped_with_a_warning()
    {
        var store = new FakeLinkStore();
        store.Documents["docs/a.md"] = DocInfo("other-hash", (0, 0, 1, 1));

        var result = await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace,
            Repository,
            [DocText("PAY-1\n"), new DocumentLinkInput("docs/gone.md", "PAY-2\n", "h")],
            Ct);

        Assert.Empty(store.Saved);
        Assert.Equal(2, result.Warnings.Count);
    }

    [Fact]
    public async Task Warnings_are_bounded()
    {
        var store = new FakeLinkStore();
        var docs = Enumerable.Range(0, LinkLimits.MaxWarnings + 5)
            .Select(i => new DocumentLinkInput($"docs/{i}.md", "PAY-1\n", "h"))
            .ToList();

        var result = await new ExplicitLinkService(store).LinkDocumentsAsync(Workspace, Repository, docs, Ct);

        Assert.Equal(LinkLimits.MaxWarnings, result.Warnings.Count);
    }

    [Fact]
    public async Task Input_over_the_item_cap_is_rejected()
    {
        var commits = Enumerable.Range(0, LinkLimits.MaxItemsPerCall + 1).Select(i => new CommitInput("s" + i, "PAY-1")).ToList();

        await Assert.ThrowsAsync<ArgumentException>(() => new ExplicitLinkService(new FakeLinkStore()).LinkGitAsync(Git(commits: commits), Ct));
    }

    [Fact]
    public async Task Every_record_has_valid_evidence()
    {
        var store = new FakeLinkStore();
        store.Documents["docs/a.md"] = DocInfo("h1", (0, 0, 1, 2));
        await new ExplicitLinkService(store).LinkGitAsync(
            Git(commits: [new CommitInput("abc", "PAY-1")], branches: ["PAY-2-x"], prs: [new PullRequestInput(1, "PAY-3", null)]), Ct);
        await new ExplicitLinkService(store).LinkDocumentsAsync(Workspace, Repository, [DocText("PAY-4\n")], Ct);

        Assert.Equal(4, store.Saved.Count);
        Assert.All(store.Saved, l => l.Evidence.Validate());
    }

    [Fact]
    public async Task Key_and_type_name_in_one_section_become_a_candidate_for_the_declaring_file()
    {
        var store = new FakeLinkStore();
        store.Issues.Add("PAY-1");
        var fileId = Guid.NewGuid();
        store.Files["src/Orders/OrderService.cs"] = fileId;
        store.TypeSymbols["OrderService"] = ["src/Orders/OrderService.cs"];
        store.Documents["docs/a.md"] = DocInfo("h1", (1, 1, 1, 3));

        await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# Orders\nPAY-1 changes OrderService\n")], Ct);

        var candidate = Assert.Single(store.Candidates);
        Assert.Equal("PAY-1", candidate.IssueKey);
        Assert.Equal("src/Orders/OrderService.cs", candidate.Path);
        Assert.Equal(fileId, candidate.FileId);
        Assert.Equal(Confidence.Low, candidate.Confidence);
        Assert.Equal(2, candidate.Evidence.StartLine);
        Assert.Equal("PAY-1", candidate.Evidence.JiraKey);
        Assert.DoesNotContain(store.Saved, l => l.Type == RelationshipType.MentionsFile);
    }

    [Fact]
    public async Task Key_and_type_name_in_different_sections_make_no_candidate()
    {
        var store = new FakeLinkStore();
        store.Issues.Add("PAY-1");
        store.Files["src/Orders/OrderService.cs"] = Guid.NewGuid();
        store.TypeSymbols["OrderService"] = ["src/Orders/OrderService.cs"];
        store.Documents["docs/a.md"] = DocInfo("h1", (1, 1, 1, 2), (2, 1, 3, 4));

        await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# A\nPAY-1 here\n# B\nOrderService here\n")], Ct);

        Assert.Empty(store.Candidates);
    }

    [Fact]
    public async Task Type_name_declared_in_two_files_is_skipped_as_ambiguous()
    {
        var store = new FakeLinkStore();
        store.Issues.Add("PAY-1");
        store.Files["src/A/Shared.cs"] = Guid.NewGuid();
        store.Files["src/B/Shared.cs"] = Guid.NewGuid();
        store.TypeSymbols["SharedHelper"] = ["src/A/Shared.cs", "src/B/Shared.cs"];
        store.Documents["docs/a.md"] = DocInfo("h1", (1, 1, 1, 3));

        await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# Pay\nPAY-1 uses SharedHelper\n")], Ct);

        Assert.Empty(store.Candidates);
    }

    [Fact]
    public async Task Type_name_whose_declaring_file_is_not_current_makes_no_candidate()
    {
        var store = new FakeLinkStore();
        store.Issues.Add("PAY-1");
        store.TypeSymbols["OrderService"] = ["src/Orders/Deleted.cs"];
        store.Documents["docs/a.md"] = DocInfo("h1", (1, 1, 1, 3));

        await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# Pay\nPAY-1 uses OrderService\n")], Ct);

        Assert.Empty(store.Candidates);
    }

    [Fact]
    public async Task Key_and_file_named_in_one_section_become_a_candidate_with_provenance()
    {
        var store = new FakeLinkStore();
        store.Issues.Add("PAY-1");
        var fileId = Guid.NewGuid();
        store.Files["src/Pay.cs"] = fileId;
        store.Documents["docs/a.md"] = DocInfo("h1", (1, 1, 1, 3));

        var result = await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# Pay\nPAY-1 covers `src/Pay.cs`\n")], Ct);

        var candidate = Assert.Single(store.Candidates);
        Assert.Equal("PAY-1", candidate.IssueKey);
        Assert.Equal("src/Pay.cs", candidate.Path);
        Assert.Equal(fileId, candidate.FileId);
        Assert.Equal(Confidence.Low, candidate.Confidence);
        Assert.Equal(EntityKind.Section, candidate.Evidence.SourceKind);
        Assert.Equal(2, candidate.Evidence.DocumentVersion);
        Assert.Equal(2, candidate.Evidence.StartLine);
        Assert.Equal("PAY-1", candidate.Evidence.JiraKey);
        Assert.Equal(1, result.Candidates);

        // The stated links are still stored as facts; the candidate is in addition to them.
        Assert.Contains(store.Saved, l => l.Type == RelationshipType.MentionsIssue && l.TargetKey == "PAY-1");
        Assert.Contains(store.Saved, l => l.Type == RelationshipType.MentionsFile && l.TargetKey == "src/Pay.cs");
    }

    [Fact]
    public async Task No_candidate_when_the_issue_is_not_ingested()
    {
        var store = new FakeLinkStore();
        var fileId = Guid.NewGuid();
        store.Files["src/Pay.cs"] = fileId;
        store.Documents["docs/a.md"] = DocInfo("h1", (1, 1, 1, 3));

        var result = await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# Pay\nPAY-1 covers `src/Pay.cs`\n")], Ct);

        Assert.Empty(store.Candidates);
        Assert.Equal(0, result.Candidates);
        Assert.Contains(store.Saved, l => l.Type == RelationshipType.MentionsIssue && l.TargetKey == "PAY-1" && l.TargetId is null);
    }

    [Fact]
    public async Task No_candidate_when_the_key_and_the_file_are_in_different_sections()
    {
        var store = new FakeLinkStore();
        store.Issues.Add("PAY-1");
        store.Files["src/Pay.cs"] = Guid.NewGuid();
        store.Documents["docs/a.md"] = DocInfo("h1", (1, 1, 1, 2), (2, 1, 3, 4));

        await new ExplicitLinkService(store).LinkDocumentsAsync(
            Workspace, Repository, [DocText("# A\nPAY-1 here\n# B\nSee `src/Pay.cs`\n")], Ct);

        Assert.Empty(store.Candidates);
    }

    [Fact]
    public async Task Jira_key_in_a_source_comment_is_stored_against_the_file_at_that_commit()
    {
        var store = new FakeLinkStore();
        store.Chunks.Add(new SourceChunkText("src/Pay.cs", "CSharp", "abc123", 10, "// PAY-1 handles refunds\nvar x = \"PAY-2\";\n"));

        var result = await new ExplicitLinkService(store).LinkSourceCommentsAsync(Workspace, Repository, Ct);

        var link = Assert.Single(store.Saved);
        Assert.Equal(EntityKind.File, link.SourceKind);
        Assert.Equal(LinkSourceIds.ForSourceFile(Repository.ToString(), "src/Pay.cs", "abc123"), link.SourceId);
        Assert.Equal(RelationshipType.MentionsIssue, link.Type);
        Assert.Equal("PAY-1", link.TargetKey);
        Assert.Equal(EntityKind.File, link.Evidence.SourceKind);
        Assert.Equal("abc123", link.Evidence.CommitSha);
        Assert.Equal(10, link.Evidence.StartLine);
        Assert.Equal(0, result.Candidates);
    }
}

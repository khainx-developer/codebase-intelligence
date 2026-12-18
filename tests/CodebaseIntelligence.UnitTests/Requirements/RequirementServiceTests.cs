using System.ComponentModel.DataAnnotations;
using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Requirements;

public sealed class RequirementServiceTests
{
    private static readonly RequirementFilter NoFilter = new(null, null);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly WorkspaceId _ws = WorkspaceId.New();
    private readonly RepositoryId _repo = RepositoryId.New();
    private readonly FakeIssueReader _issues = new();
    private readonly FakeDocumentReader _documents = new();
    private readonly FakeLinkReader _links = new();
    private readonly ContextLimitsOptions _limits = new();

    private RequirementService Service() => new(_issues, _documents, _links, new MarkingRedactor(), _limits);

    private void SeedHits(int count, RequirementSourceType type = RequirementSourceType.Issue, float score = 0.5f)
    {
        for (var i = 0; i < count; i++)
        {
            _issues.Hits.Add(new RequirementHitRow(type, Guid.NewGuid(), $"PAY-{i + 1}", "Title " + i, "snippet " + i, score, "summary"));
        }
    }

    private IssueRow SeedIssue(string key = "PAY-1", string description = "Pay by card")
    {
        var issue = FakeIssueReader.Issue(_ws, key, "Pay by card", description);
        _issues.Issues.Add(issue);
        return issue;
    }

    private void SeedCriterion(IssueRow issue, int ordinal, string text) =>
        _issues.Criteria.Add(new AcceptanceCriterionRow(AcceptanceCriterionId.For(issue.Id, ordinal), ordinal, text, issue.Key, issue.SourceUrl, DateTimeOffset.UnixEpoch, Origin.SourceSystem));

    private static LinkEdgeRow Edge(
        EntityKind sourceKind,
        Guid sourceId,
        RelationshipType type,
        EntityKind? targetKind,
        Guid? targetId,
        Origin origin,
        RepositoryId? repo = null,
        LinkEvidence? link = null,
        string? external = null,
        string marker = "jira:PAY-1@2024-05-01T10:00:00Z",
        string? targetPath = null,
        string? targetSha = null) =>
        new(
            RelationshipId.For(sourceKind, sourceId, type, targetKind ?? EntityKind.Issue, targetId ?? Guid.NewGuid(), external),
            sourceKind,
            sourceId,
            type,
            targetKind,
            targetId,
            external,
            origin,
            repo,
            new SourceEvidence(null, link?.ToMarker() ?? marker, link?.StartLine ?? 0, link?.EndLine ?? 0),
            link,
            targetPath,
            targetSha);

    private (DocumentId Document, SectionId Section) SeedDocumentSection(string path = "docs/pay.md", int version = 2)
    {
        var document = DocumentId.For(_ws, _repo, path);
        var section = SectionId.For(document, 1);
        _documents.Documents.Add(new DocumentRow(document, _repo, path, "hash", version, Origin.SourceSystem));
        _documents.Sections.Add(new SectionRow(section, document, _repo, path, version, 1, 1, "Card payments", "text", 3, 9, Origin.SourceSystem));
        return (document, section);
    }

    private LinkEdgeRow SectionMentions(IssueRow issue, SectionId section, string path = "docs/pay.md", int version = 2) =>
        Edge(
            EntityKind.Section,
            section.Value,
            RelationshipType.MentionsIssue,
            EntityKind.Issue,
            issue.Id.Value,
            Origin.SourceLink,
            _repo,
            new LinkEvidence(_repo.ToString(), EntityKind.Section, path, version, null, 4, 4, issue.Key));

    [Fact]
    public async Task Search_paging_returns_every_item_once_across_pages_of_10_10_5()
    {
        SeedHits(25);
        var service = Service();
        var seen = new List<RequirementHit>();
        string? cursor = null;
        var sizes = new List<int>();
        var truncated = new List<bool>();
        do
        {
            var result = await service.SearchRequirementsAsync(_ws, "checkout", NoFilter, new PageRequest(10, cursor), Ct);
            Assert.Equal(ServiceOutcome.Ok, result.Outcome);
            sizes.Add(result.Value!.Items.Count);
            truncated.Add(result.Value.Truncated);
            seen.AddRange(result.Value.Items);
            cursor = result.Value.NextCursor;
        }
        while (cursor is not null);

        Assert.Equal([10, 10, 5], sizes);
        Assert.Equal([true, true, false], truncated);
        Assert.Equal(25, seen.Select(h => h.IssueKey).Distinct().Count());
    }

    [Fact]
    public async Task Limit_defaults_to_50_clamps_to_200_with_a_warning_and_rejects_zero()
    {
        SeedHits(250);
        var service = Service();

        var defaulted = await service.SearchRequirementsAsync(_ws, "checkout", NoFilter, new PageRequest(null, null), Ct);
        var clamped = await service.SearchRequirementsAsync(_ws, "checkout", NoFilter, new PageRequest(500, null), Ct);
        var zero = await service.SearchRequirementsAsync(_ws, "checkout", NoFilter, new PageRequest(0, null), Ct);

        Assert.Equal(50, defaulted.Value!.Items.Count);
        Assert.Equal(200, clamped.Value!.Items.Count);
        Assert.Contains(PageLimitHelper.MaxLimitWarning, clamped.Value.Warnings);
        Assert.Equal(ServiceOutcome.Invalid, zero.Outcome);
    }

    [Fact]
    public async Task A_cursor_from_another_query_filter_or_workspace_is_invalid()
    {
        SeedHits(5);
        var service = Service();
        var first = await service.SearchRequirementsAsync(_ws, "checkout", NoFilter, new PageRequest(2, null), Ct);
        var cursor = first.Value!.NextCursor;

        var otherQuery = await service.SearchRequirementsAsync(_ws, "refund", NoFilter, new PageRequest(2, cursor), Ct);
        var otherFilter = await service.SearchRequirementsAsync(_ws, "checkout", new RequirementFilter("OPS", null), new PageRequest(2, cursor), Ct);
        var otherWorkspace = await service.SearchRequirementsAsync(WorkspaceId.New(), "checkout", NoFilter, new PageRequest(2, cursor), Ct);
        var garbage = await service.SearchRequirementsAsync(_ws, "checkout", NoFilter, new PageRequest(2, "not-a-cursor"), Ct);

        Assert.All(new[] { otherQuery, otherFilter, otherWorkspace, garbage }, r => Assert.Equal(ServiceOutcome.Invalid, r.Outcome));
    }

    [Fact]
    public async Task An_unparseable_query_is_invalid_before_any_read()
    {
        var result = await Service().SearchRequirementsAsync(_ws, "   ", NoFilter, new PageRequest(null, null), Ct);

        Assert.Equal(ServiceOutcome.Invalid, result.Outcome);
        Assert.Equal(0, _issues.Calls);
    }

    [Fact]
    public async Task An_issue_key_query_is_passed_to_the_reader_as_an_exact_key()
    {
        SeedHits(1);
        var service = Service();

        await service.SearchRequirementsAsync(_ws, " pay-7 ", NoFilter, new PageRequest(null, null), Ct);
        Assert.Equal("PAY-7", _issues.LastExactKey);

        await service.SearchRequirementsAsync(_ws, "settlement batch", NoFilter, new PageRequest(null, null), Ct);
        Assert.Null(_issues.LastExactKey);
    }

    [Fact]
    public async Task Hits_are_labelled_with_their_source_and_carry_origin_and_evidence()
    {
        _issues.Hits.Add(new RequirementHitRow(RequirementSourceType.Issue, Guid.NewGuid(), "PAY-1", "T", "s", 0.9f, "summary"));
        _issues.Hits.Add(new RequirementHitRow(RequirementSourceType.AcceptanceCriterion, Guid.NewGuid(), "PAY-2", "T", "s", 0.8f, "acceptance_criterion"));

        var result = await Service().SearchRequirementsAsync(_ws, "checkout", NoFilter, new PageRequest(null, null), Ct);

        Assert.Equal(["Issue", "AcceptanceCriterion"], result.Value!.Items.Select(h => h.SourceType).ToArray());
        Assert.All(result.Value.Items, h =>
        {
            Assert.Equal(Origin.SourceSystem, h.Origin);
            Assert.Equal(h.IssueKey, h.Evidence.JiraKey);
        });
    }

    [Fact]
    public async Task Snippets_pass_through_the_secret_redactor_and_are_bounded()
    {
        _issues.Hits.Add(new RequirementHitRow(RequirementSourceType.Issue, Guid.NewGuid(), "PAY-1", "T", "use token=abc123 now " + new string('x', 1000), 0.9f, "summary"));

        var result = await Service().SearchRequirementsAsync(_ws, "checkout", NoFilter, new PageRequest(null, null), Ct);

        var snippet = Assert.Single(result.Value!.Items).Snippet;
        Assert.DoesNotContain("abc123", snippet, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", snippet, StringComparison.Ordinal);
        Assert.True(snippet.Length <= 300);
    }

    [Fact]
    public void Ranking_weights_put_fields_in_the_documented_order()
    {
        Assert.True(RankingWeights.IssueKeyExact > RankingWeights.IssueSummary);
        Assert.True(RankingWeights.IssueSummary > RankingWeights.AcceptanceCriterion);
        Assert.True(RankingWeights.AcceptanceCriterion > RankingWeights.IssueDescription);
        Assert.True(RankingWeights.IssueDescription > RankingWeights.IssueComment);
        Assert.True(RankingWeights.IssueComment > 0);
        Assert.True(RankingWeights.SectionTitle > RankingWeights.SectionBody);
        Assert.True(RankingWeights.SectionBody > RankingWeights.DocumentPath);
        Assert.True(RankingWeights.DocumentPath > 0);
    }

    [Fact]
    public async Task Context_returns_issue_criteria_a_document_section_and_a_code_path_with_evidence()
    {
        var issue = SeedIssue();
        SeedCriterion(issue, 0, "criterion 0");
        SeedCriterion(issue, 1, "criterion 1");
        var (_, section) = SeedDocumentSection();
        _links.Edges.Add(SectionMentions(issue, section));
        _links.Edges.Add(Edge(
            EntityKind.Section,
            section.Value,
            RelationshipType.MentionsFile,
            EntityKind.File,
            Guid.NewGuid(),
            Origin.SourceLink,
            _repo,
            new LinkEvidence(_repo.ToString(), EntityKind.Section, "docs/pay.md", 2, null, 6, 6, null),
            targetPath: "src/Pay.cs",
            targetSha: new string('a', 40)));

        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        var context = result.Value!;
        Assert.Equal("PAY-1", context.Issue.Evidence.JiraKey);
        Assert.Equal(2, context.AcceptanceCriteria.Count);
        Assert.All(context.AcceptanceCriteria, c => Assert.Equal("PAY-1", c.Evidence.JiraKey));
        Assert.Equal(2, context.Links.Count);
        var empty = new EvidenceRef(null, null, null, null, null, null, null, null, null);
        Assert.All(context.Links, l =>
        {
            Assert.Equal(Origin.SourceLink, l.Origin);
            Assert.NotEqual(empty, l.Evidence);
            Assert.True(l.Resolved);
        });

        var sectionLink = Assert.Single(context.Links, l => l.Kind == ContextLinkKind.DocumentSection);
        Assert.Equal(section.Value, sectionLink.Evidence.SectionId);
        Assert.Equal(2, sectionLink.Evidence.DocumentVersion);
        Assert.NotNull(sectionLink.Evidence.DocumentId);
        Assert.Equal("docs/pay.md", sectionLink.Evidence.Path);
        Assert.Equal("Card payments", sectionLink.Title);

        var codeLink = Assert.Single(context.Links, l => l.Kind == ContextLinkKind.Code);
        Assert.Equal("src/Pay.cs", codeLink.Path);
        Assert.Equal(_repo.Value, codeLink.Evidence.RepositoryId);
        Assert.Equal(new string('a', 40), codeLink.Evidence.CommitSha);
        Assert.Equal((6, 6), (codeLink.Evidence.StartLine, codeLink.Evidence.EndLine));
        Assert.Empty(context.Warnings);
        Assert.False(context.Truncated);
    }

    [Fact]
    public async Task Context_without_links_returns_the_issue_and_criteria_and_no_error()
    {
        var issue = SeedIssue();
        SeedCriterion(issue, 0, "only");

        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        Assert.Single(result.Value!.AcceptanceCriteria);
        Assert.Empty(result.Value.Links);
        Assert.Null(result.Value.Comments);
    }

    [Fact]
    public async Task An_unknown_key_is_not_found_with_no_detail_and_a_blank_key_is_invalid()
    {
        SeedIssue();

        var unknown = await Service().GetIssueContextAsync(_ws, "PAY-404", false, Ct);
        var blank = await Service().GetIssueContextAsync(_ws, "  ", false, Ct);

        Assert.Equal(new ServiceResult<IssueContext>(ServiceOutcome.NotFound, null, null), unknown);
        Assert.Equal(ServiceOutcome.Invalid, blank.Outcome);
    }

    [Fact]
    public async Task Comments_are_returned_only_when_asked_for_and_are_bounded()
    {
        var issue = SeedIssue();
        for (var i = 0; i < 5; i++)
        {
            _issues.Comments.Add(new IssueCommentRow(IssueCommentId.For(issue.Id, "c" + i), "c" + i, "Ada", DateTimeOffset.UnixEpoch, "body " + i));
        }

        _limits.MaxComments = 2;
        var without = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);
        var with = await Service().GetIssueContextAsync(_ws, "PAY-1", true, Ct);

        Assert.Null(without.Value!.Comments);
        Assert.Equal(2, with.Value!.Comments!.Count);
        Assert.True(with.Value.Truncated);
        Assert.Contains(with.Value.Warnings, w => w.Contains("comments", StringComparison.Ordinal));
        Assert.All(with.Value.Comments, c => Assert.Equal("PAY-1", c.Evidence.JiraKey));
    }

    [Fact]
    public async Task An_edge_that_names_the_key_as_external_is_an_unresolved_link_with_a_warning()
    {
        var issue = SeedIssue();
        _links.Edges.Add(Edge(
            EntityKind.Commit,
            LinkSourceIds.ForCommit(_repo.ToString(), "abc"),
            RelationshipType.MentionsIssue,
            null,
            null,
            Origin.SourceLink,
            _repo,
            new LinkEvidence(_repo.ToString(), EntityKind.Commit, "abc", null, "abc", 1, 1, issue.Key),
            external: issue.Key));

        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        var link = Assert.Single(result.Value!.Links);
        Assert.False(link.Resolved);
        Assert.Equal(ContextLinkKind.Unresolved, link.Kind);
        Assert.Equal("PAY-1", link.ExternalKey);
        Assert.Equal("abc", link.Evidence.CommitSha);
        Assert.Single(result.Value.Warnings);
    }

    [Fact]
    public async Task A_link_to_an_issue_that_is_not_ingested_is_unresolved_with_a_warning()
    {
        var issue = SeedIssue();
        _links.Edges.Add(Edge(EntityKind.Issue, issue.Id.Value, RelationshipType.LinksTo, EntityKind.Issue, IssueId.For(_ws, "PAY-9").Value, Origin.SourceSystem));

        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        var link = Assert.Single(result.Value!.Links);
        Assert.False(link.Resolved);
        Assert.Equal("PAY-1", link.Evidence.JiraKey);
        Assert.Single(result.Value.Warnings);
    }

    [Fact]
    public async Task A_link_to_an_inactive_document_or_a_replaced_section_is_unresolved_not_an_error()
    {
        var issue = SeedIssue();
        var (document, section) = SeedDocumentSection();
        _links.Edges.Add(SectionMentions(issue, section));

        _documents.Documents.Clear();
        var inactive = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        _documents.Documents.Add(new DocumentRow(document, _repo, "docs/pay.md", "hash", 3, Origin.SourceSystem));
        _documents.Sections.Clear();
        var replaced = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        foreach (var result in new[] { inactive, replaced })
        {
            Assert.Equal(ServiceOutcome.Ok, result.Outcome);
            var link = Assert.Single(result.Value!.Links);
            Assert.False(link.Resolved);
            Assert.Equal(ContextLinkKind.DocumentSection, link.Kind);
            Assert.Equal(section.Value, link.Evidence.SectionId);
            Assert.NotEmpty(result.Value.Warnings);
        }
    }

    [Fact]
    public async Task A_link_recorded_at_an_older_document_version_warns()
    {
        var issue = SeedIssue();
        var (_, section) = SeedDocumentSection(version: 3);
        _links.Edges.Add(SectionMentions(issue, section, version: 2));

        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        Assert.True(Assert.Single(result.Value!.Links).Resolved);
        Assert.Contains(result.Value.Warnings, w => w.Contains("version 2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Long_text_is_cut_at_the_caps_and_each_cut_is_named_in_a_warning()
    {
        var issue = SeedIssue(description: new string('d', 100_000));
        SeedCriterion(issue, 0, new string('c', 100_000));
        _issues.Comments.Add(new IssueCommentRow(IssueCommentId.For(issue.Id, "c0"), "c0", "Ada", DateTimeOffset.UnixEpoch, new string('m', 100_000)));

        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", true, Ct);

        var context = result.Value!;
        Assert.Equal(_limits.MaxDescriptionChars, context.Issue.Description.Length);
        Assert.True(context.Issue.DescriptionTruncated);
        Assert.Equal(_limits.MaxDescriptionChars, context.AcceptanceCriteria[0].Text.Length);
        Assert.True(context.AcceptanceCriteria[0].TextTruncated);
        Assert.Equal(_limits.MaxCommentChars, context.Comments![0].Body.Length);
        Assert.True(context.Comments[0].BodyTruncated);
        Assert.True(context.Truncated);
        Assert.Contains(context.Warnings, w => w.Contains("description", StringComparison.Ordinal));
        Assert.Contains(context.Warnings, w => w.Contains("acceptance criterion 0", StringComparison.Ordinal));
        Assert.Contains(context.Warnings, w => w.Contains("comment c0", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Links_beyond_the_cap_are_cut_with_a_warning()
    {
        var issue = SeedIssue();
        for (var i = 0; i < 4; i++)
        {
            var other = FakeIssueReader.Issue(_ws, "PAY-" + (10 + i));
            _issues.Issues.Add(other);
            _links.Edges.Add(Edge(EntityKind.Issue, issue.Id.Value, RelationshipType.LinksTo, EntityKind.Issue, other.Id.Value, Origin.SourceSystem));
        }

        _limits.MaxLinks = 3;
        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        Assert.Equal(3, result.Value!.Links.Count);
        Assert.True(result.Value.Truncated);
        Assert.Contains(result.Value.Warnings, w => w.Contains("links", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Description_criteria_and_comments_pass_through_the_secret_redactor()
    {
        var issue = SeedIssue(description: "call with token=abc123 only");
        SeedCriterion(issue, 0, "header token=zzz999");
        _issues.Comments.Add(new IssueCommentRow(IssueCommentId.For(issue.Id, "c0"), "c0", "Ada", DateTimeOffset.UnixEpoch, "try token=qqq111"));

        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", true, Ct);

        var context = result.Value!;
        Assert.DoesNotContain("abc123", context.Issue.Description, StringComparison.Ordinal);
        Assert.DoesNotContain("zzz999", context.AcceptanceCriteria[0].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("qqq111", context.Comments![0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Facts_keep_their_origin_and_stored_text_is_never_replaced()
    {
        var issue = SeedIssue(description: "exact stored description");
        SeedCriterion(issue, 0, "stored criterion");
        var (_, section) = SeedDocumentSection();
        _links.Edges.Add(SectionMentions(issue, section));

        var result = await Service().GetIssueContextAsync(_ws, "PAY-1", false, Ct);

        var context = result.Value!;
        Assert.Equal("exact stored description", context.Issue.Description);
        Assert.Equal("stored criterion", context.AcceptanceCriteria[0].Text);
        Assert.Equal(Origin.SourceSystem, context.Issue.Origin);
        Assert.All(context.AcceptanceCriteria, c => Assert.Equal(Origin.SourceSystem, c.Origin));
        Assert.All(context.Links, l => Assert.NotEqual(Origin.AiInferred, l.Origin));
    }

    [Fact]
    public async Task Related_issues_come_only_from_stored_edges_with_the_right_relation_and_origin()
    {
        var issue = SeedIssue("PAY-1");
        var linked = FakeIssueReader.Issue(_ws, "PAY-2", "linked");
        var sibling = FakeIssueReader.Issue(_ws, "PAY-3", "sibling in epic");
        var epic = FakeIssueReader.Issue(_ws, "PAY-100", "the epic");
        var viaCommit = FakeIssueReader.Issue(_ws, "PAY-4", "same commit");
        var unrelated = FakeIssueReader.Issue(_ws, "PAY-5", "no edge at all");
        _issues.Issues.AddRange([linked, sibling, epic, viaCommit, unrelated]);

        _links.Edges.Add(Edge(EntityKind.Issue, issue.Id.Value, RelationshipType.LinksTo, EntityKind.Issue, linked.Id.Value, Origin.SourceSystem));
        _links.Edges.Add(Edge(EntityKind.Issue, issue.Id.Value, RelationshipType.EpicOf, EntityKind.Issue, epic.Id.Value, Origin.SourceSystem));
        _links.Edges.Add(Edge(EntityKind.Issue, sibling.Id.Value, RelationshipType.EpicOf, EntityKind.Issue, epic.Id.Value, Origin.SourceSystem, marker: "jira:PAY-3@2024-05-01T10:00:00Z"));

        var commit = LinkSourceIds.ForCommit(_repo.ToString(), "abc");
        LinkEvidence CommitEvidence(string key) => new(_repo.ToString(), EntityKind.Commit, "abc", null, "abc", 1, 1, key);
        _links.Edges.Add(Edge(EntityKind.Commit, commit, RelationshipType.MentionsIssue, EntityKind.Issue, issue.Id.Value, Origin.SourceLink, _repo, CommitEvidence("PAY-1")));
        _links.Edges.Add(Edge(EntityKind.Commit, commit, RelationshipType.MentionsIssue, EntityKind.Issue, viaCommit.Id.Value, Origin.SourceLink, _repo, CommitEvidence("PAY-4")));

        var result = await Service().GetRelatedIssuesAsync(_ws, "PAY-1", new PageRequest(null, null), Ct);

        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        var related = result.Value!.Items.ToDictionary(r => r.Key + ":" + r.Relation);
        Assert.Equal(
            ["PAY-100:EpicOf", "PAY-2:LinksTo", "PAY-3:SharedEpic", "PAY-4:SourceLink"],
            related.Keys.Order().ToArray());
        Assert.Equal(Origin.SourceSystem, related["PAY-2:LinksTo"].Origin);
        Assert.Equal(Origin.SourceLink, related["PAY-4:SourceLink"].Origin);
        Assert.Equal("PAY-4", related["PAY-4:SourceLink"].Evidence.JiraKey);
        Assert.Equal("abc", related["PAY-4:SourceLink"].Evidence.CommitSha);
        Assert.Equal("PAY-3", related["PAY-3:SharedEpic"].Evidence.JiraKey);
        Assert.All(result.Value.Items, r => Assert.NotNull(r.Evidence.JiraKey ?? r.Evidence.CommitSha));
    }

    [Fact]
    public async Task An_issue_that_points_at_this_one_is_related_with_the_inverse_relation()
    {
        var issue = SeedIssue("PAY-1");
        var child = FakeIssueReader.Issue(_ws, "PAY-2", "child");
        _issues.Issues.Add(child);
        _links.Edges.Add(Edge(EntityKind.Issue, child.Id.Value, RelationshipType.ParentOf, EntityKind.Issue, issue.Id.Value, Origin.SourceSystem, marker: "jira:PAY-2@2024-05-01T10:00:00Z"));

        var result = await Service().GetRelatedIssuesAsync(_ws, "PAY-1", new PageRequest(null, null), Ct);

        var related = Assert.Single(result.Value!.Items);
        Assert.Equal(("PAY-2", "InverseParentOf"), (related.Key, related.Relation));
    }

    [Fact]
    public async Task Related_issues_page_without_duplicates_and_reject_foreign_cursors()
    {
        var issue = SeedIssue("PAY-1");
        for (var i = 0; i < 5; i++)
        {
            var other = FakeIssueReader.Issue(_ws, "PAY-" + (10 + i));
            _issues.Issues.Add(other);
            _links.Edges.Add(Edge(EntityKind.Issue, issue.Id.Value, RelationshipType.LinksTo, EntityKind.Issue, other.Id.Value, Origin.SourceSystem));
        }

        var service = Service();
        var keys = new List<string>();
        string? cursor = null;
        var pages = 0;
        do
        {
            var result = await service.GetRelatedIssuesAsync(_ws, "PAY-1", new PageRequest(2, cursor), Ct);
            keys.AddRange(result.Value!.Items.Select(r => r.Key));
            cursor = result.Value.NextCursor;
            pages++;
        }
        while (cursor is not null);

        Assert.Equal(3, pages);
        Assert.Equal(5, keys.Distinct().Count());

        var first = await service.GetRelatedIssuesAsync(_ws, "PAY-1", new PageRequest(2, null), Ct);
        _issues.Issues.Add(FakeIssueReader.Issue(_ws, "PAY-2"));
        var foreign = await service.GetRelatedIssuesAsync(_ws, "PAY-2", new PageRequest(2, first.Value!.NextCursor), Ct);
        Assert.Equal(ServiceOutcome.Invalid, foreign.Outcome);
    }

    [Fact]
    public async Task Related_issues_of_an_unknown_key_are_not_found()
    {
        var result = await Service().GetRelatedIssuesAsync(_ws, "PAY-404", new PageRequest(null, null), Ct);

        Assert.Equal(new ServiceResult<Page<RelatedIssue>>(ServiceOutcome.NotFound, null, null), result);
    }

    [Fact]
    public async Task Related_issues_that_are_not_ingested_are_left_out_with_a_warning()
    {
        var issue = SeedIssue("PAY-1");
        _links.Edges.Add(Edge(EntityKind.Issue, issue.Id.Value, RelationshipType.LinksTo, EntityKind.Issue, IssueId.For(_ws, "PAY-9").Value, Origin.SourceSystem));

        var result = await Service().GetRelatedIssuesAsync(_ws, "PAY-1", new PageRequest(null, null), Ct);

        Assert.Empty(result.Value!.Items);
        Assert.Single(result.Value.Warnings);
    }

    [Fact]
    public void Context_limits_reject_zero_and_negative_caps()
    {
        Assert.Empty(Validate(new ContextLimitsOptions()));

        foreach (var broken in new[]
                 {
                     new ContextLimitsOptions { MaxSectionTextChars = 0 },
                     new ContextLimitsOptions { MaxDescriptionChars = -1 },
                     new ContextLimitsOptions { MaxCommentChars = 0 },
                     new ContextLimitsOptions { MaxComments = 0 },
                     new ContextLimitsOptions { MaxLinks = -5 },
                 })
        {
            Assert.Single(Validate(broken));
        }
    }

    private static List<ValidationResult> Validate(ContextLimitsOptions options)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(options, new ValidationContext(options), results, validateAllProperties: true);
        return results;
    }
}

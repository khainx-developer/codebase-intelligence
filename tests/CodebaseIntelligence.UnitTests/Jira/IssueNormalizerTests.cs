using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Connectors.Jira;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Jira;

public sealed class IssueNormalizerTests
{
    private readonly CapturedLogs _logs = new();

    private IssueSnapshot Normalize(JsonElement issue, JsonElement? extra = null) =>
        new IssueNormalizer(new CapturingLogger<IssueNormalizer>(_logs)).Normalize(issue, "https://example.atlassian.net", JiraFixtures.FieldId, extra);

    private IssueSnapshot WithField(string fieldJson)
    {
        var json = JiraFixtures.Read("issue-subtask.json")
            .Replace("\"summary\": \"Refund flow\"", $"\"summary\": \"Refund flow\", \"{JiraFixtures.FieldId}\": {fieldJson}", StringComparison.Ordinal);
        return Normalize(JsonDocument.Parse(json).RootElement);
    }

    [Fact]
    public void Provenance_comes_from_the_payload()
    {
        var snapshot = Normalize(JiraFixtures.Json("issue-full.json"));

        Assert.Equal("PAY-1", snapshot.Key);
        Assert.Equal("PAY", snapshot.ProjectKey);
        Assert.Equal("Pay by card", snapshot.Summary);
        Assert.Equal("Body of PAY-1", snapshot.Description);
        Assert.Equal("https://example.atlassian.net/browse/PAY-1", snapshot.SourceUrl);
        Assert.Equal(new DateTimeOffset(2024, 5, 1, 10, 0, 0, TimeSpan.Zero), snapshot.Updated);
    }

    [Fact]
    public void Acceptance_criteria_list_yields_three_ordered_rows()
    {
        var snapshot = Normalize(JiraFixtures.Json("issue-full.json"));

        Assert.Equal(["Card is charged once", "Receipt is emailed", "Declines show a clear message"], snapshot.AcceptanceCriteria);
    }

    [Fact]
    public void Acceptance_criteria_string_lines_yield_three_rows()
    {
        var snapshot = WithField("\"- one\\n* two\\n\\n3. three\"");

        Assert.Equal(["one", "two", "three"], snapshot.AcceptanceCriteria);
    }

    [Fact]
    public void Acceptance_criteria_array_yields_three_rows()
    {
        var snapshot = WithField("[\"one\", \"two\", \"three\"]");

        Assert.Equal(["one", "two", "three"], snapshot.AcceptanceCriteria);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    public void Null_or_empty_field_yields_no_criteria_and_no_warning(string field)
    {
        Assert.Empty(WithField(field).AcceptanceCriteria);
        Assert.Empty(_logs.Lines);
    }

    [Fact]
    public void Absent_field_yields_no_criteria_and_no_warning()
    {
        var snapshot = Normalize(JiraFixtures.Json("issue-subtask.json"));

        Assert.Empty(snapshot.AcceptanceCriteria);
        Assert.Empty(_logs.Lines);
    }

    [Theory]
    [InlineData("42")]
    [InlineData("true")]
    [InlineData("{\"foo\": 1}")]
    public void Unknown_shape_yields_no_criteria_and_logs_a_warning(string field)
    {
        Assert.Empty(WithField(field).AcceptanceCriteria);
        Assert.Contains(_logs.Lines, l => l.StartsWith("Warning", StringComparison.Ordinal));
    }

    [Fact]
    public void Epic_parent_is_an_epic_edge_and_other_parents_are_parent_edges()
    {
        var story = Normalize(JiraFixtures.Json("issue-full.json"));
        var subtask = Normalize(JiraFixtures.Json("issue-subtask.json"));

        Assert.Equal("PAY-100", story.EpicKey);
        Assert.Null(story.ParentKey);
        Assert.Null(subtask.EpicKey);
        Assert.Equal("PAY-1", subtask.ParentKey);
    }

    [Fact]
    public void Outward_and_inward_links_become_link_targets()
    {
        var story = Normalize(JiraFixtures.Json("issue-full.json"));
        var subtask = Normalize(JiraFixtures.Json("issue-subtask.json"));

        Assert.Equal([new IssueLinkSnapshot("PAY-5", "Blocks")], story.Links);
        Assert.Equal([new IssueLinkSnapshot("PAY-6", "Relates")], subtask.Links);
    }

    [Fact]
    public void Comments_carry_author_created_body_and_id()
    {
        var snapshot = Normalize(JiraFixtures.Json("issue-full.json"));

        Assert.Equal(2, snapshot.Comments.Count);
        Assert.Equal(new IssueCommentSnapshot("9001", "Ada Lovelace", new DateTimeOffset(2024, 5, 2, 8, 30, 0, TimeSpan.Zero), "Looks good"), snapshot.Comments[0]);
        Assert.Equal("9002", snapshot.Comments[1].JiraCommentId);
        Assert.Equal("Grace Hopper", snapshot.Comments[1].Author);
        Assert.Equal(new DateTimeOffset(2024, 5, 3, 8, 15, 0, TimeSpan.Zero), snapshot.Comments[1].Created);
        Assert.Equal("Needs a test", snapshot.Comments[1].Body);
    }

    [Fact]
    public void Key_longer_than_the_evidence_limit_is_rejected()
    {
        var key = "PAY-" + new string('1', JiraEvidence.MaxKeyLength);
        var json = JiraFixtures.Read("issue-subtask.json").Replace("\"PAY-2\"", $"\"{key}\"", StringComparison.Ordinal);

        Assert.Throws<InvalidOperationException>(() => Normalize(JsonDocument.Parse(json).RootElement));
    }

    [Fact]
    public void Evidence_marker_fits_the_commit_sha_column_at_the_longest_key()
    {
        var key = new string('K', JiraEvidence.MaxKeyLength);

        var marker = JiraEvidence.Marker(key, new DateTimeOffset(2024, 5, 1, 10, 0, 0, TimeSpan.Zero));

        Assert.Equal(64, marker.Length);
        Assert.Equal($"jira:{key}@2024-05-01T10:00:00Z", marker);
    }

    [Fact]
    public void Deterministic_ids_depend_on_workspace_and_key()
    {
        var a = WorkspaceId.New();
        var b = WorkspaceId.New();

        Assert.Equal(IssueId.For(a, "PAY-1"), IssueId.For(a, "PAY-1"));
        Assert.NotEqual(IssueId.For(a, "PAY-1"), IssueId.For(b, "PAY-1"));
        Assert.NotEqual(IssueId.For(a, "PAY-1"), IssueId.For(a, "PAY-2"));
    }
}

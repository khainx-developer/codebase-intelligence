using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class CandidateIdTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly Guid Issue = IssueIdFor("PAY-9");

    private static Guid IssueIdFor(string key) => IssueId.For(Workspace, key).Value;

    [Fact]
    public void Candidate_id_is_stable_for_the_same_issue_and_path()
    {
        var first = RelationshipId.ForLink(Workspace, EntityKind.Issue, Issue, null, RelationshipType.RelatesToFile, "src/a.cs");
        var second = RelationshipId.ForLink(Workspace, EntityKind.Issue, Issue, null, RelationshipType.RelatesToFile, "src/a.cs");

        Assert.Equal(first, second);
    }

    [Fact]
    public void Candidate_id_differs_from_the_stated_file_link_for_the_same_pair()
    {
        var candidate = RelationshipId.ForLink(Workspace, EntityKind.Issue, Issue, null, RelationshipType.RelatesToFile, "src/a.cs");
        var stated = RelationshipId.ForLink(Workspace, EntityKind.Issue, Issue, null, RelationshipType.MentionsFile, "src/a.cs");

        Assert.NotEqual(candidate, stated);
    }

    [Fact]
    public void Candidate_id_differs_by_workspace()
    {
        var other = new WorkspaceId(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

        var here = RelationshipId.ForLink(Workspace, EntityKind.Issue, Issue, null, RelationshipType.RelatesToFile, "src/a.cs");
        var there = RelationshipId.ForLink(other, EntityKind.Issue, Issue, null, RelationshipType.RelatesToFile, "src/a.cs");

        Assert.NotEqual(here, there);
    }

    [Fact]
    public void Source_file_id_is_commit_scoped_and_normalizes_the_path()
    {
        var a = LinkSourceIds.ForSourceFile("repo", "src/a.cs", "abc123");

        Assert.Equal(a, LinkSourceIds.ForSourceFile("repo", "src\\a.cs", "abc123"));
        Assert.NotEqual(a, LinkSourceIds.ForSourceFile("repo", "src/a.cs", "def456"));
        Assert.NotEqual(a, LinkSourceIds.ForSourceFile("other", "src/a.cs", "abc123"));
    }
}

using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class LinkIdTests
{
    private static readonly WorkspaceId WorkspaceA = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly WorkspaceId WorkspaceB = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
    private static readonly Guid Source = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static RelationshipId Id(
        WorkspaceId? workspace = null,
        EntityKind kind = EntityKind.Section,
        Guid? source = null,
        int? version = 1,
        RelationshipType type = RelationshipType.MentionsIssue,
        string target = "PAY-9") =>
        RelationshipId.ForLink(workspace ?? WorkspaceA, kind, source ?? Source, version, type, target);

    [Fact]
    public void ForLink_is_stable_for_identical_input() => Assert.Equal(Id(), Id());

    [Fact]
    public void ForLink_differs_by_workspace() => Assert.NotEqual(Id(), Id(workspace: WorkspaceB));

    [Fact]
    public void ForLink_differs_by_document_version()
    {
        Assert.NotEqual(Id(version: 1), Id(version: 2));
        Assert.NotEqual(Id(version: null), Id(version: 1));
    }

    [Fact]
    public void ForLink_differs_by_source_kind_source_type_and_target()
    {
        var id = Id();

        Assert.NotEqual(id, Id(kind: EntityKind.Document));
        Assert.NotEqual(id, Id(source: Guid.Parse("22222222-2222-2222-2222-222222222222")));
        Assert.NotEqual(id, Id(type: RelationshipType.MentionsFile));
        Assert.NotEqual(id, Id(target: "PAY-10"));
    }

    [Fact]
    public void Source_ids_are_stable_and_differ_by_repository_and_key()
    {
        Assert.Equal(LinkSourceIds.ForCommit("r1", "abc"), LinkSourceIds.ForCommit("r1", "abc"));
        Assert.NotEqual(LinkSourceIds.ForCommit("r1", "abc"), LinkSourceIds.ForCommit("r2", "abc"));
        Assert.NotEqual(LinkSourceIds.ForCommit("r1", "abc"), LinkSourceIds.ForCommit("r1", "abd"));
        Assert.NotEqual(LinkSourceIds.ForPullRequest("r1", 7), LinkSourceIds.ForPullRequest("r1", 8));
        Assert.NotEqual(LinkSourceIds.ForCommit("r1", "7"), LinkSourceIds.ForPullRequest("r1", 7));
    }

    [Fact]
    public void Branch_source_id_strips_refs_heads()
    {
        Assert.Equal(
            LinkSourceIds.ForBranch("r1", "feature/PAY-456-refund"),
            LinkSourceIds.ForBranch("r1", "refs/heads/feature/PAY-456-refund"));
        Assert.NotEqual(
            LinkSourceIds.ForBranch("r1", "feature/PAY-456-refund"),
            LinkSourceIds.ForBranch("r1", "feature/PAY-457-refund"));
    }
}

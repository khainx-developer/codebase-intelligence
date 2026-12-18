using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.Documents;

public sealed class DocumentIdTests
{
    private static readonly WorkspaceId WorkspaceA = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly WorkspaceId WorkspaceB = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
    private static readonly RepositoryId RepoA = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly RepositoryId RepoB = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));

    [Fact]
    public void Document_id_is_stable_for_the_same_workspace_repository_and_path()
    {
        var id = DocumentId.For(WorkspaceA, RepoA, "docs/guide/a.md");

        Assert.Equal(id, DocumentId.For(WorkspaceA, RepoA, "docs/guide/a.md"));
        Assert.Equal(id, DocumentId.For(WorkspaceA, RepoA, "docs\\guide\\a.md"));
        Assert.Equal(id, DocumentId.For(WorkspaceA, RepoA, "/docs/guide/a.md"));
    }

    [Fact]
    public void Document_id_differs_per_workspace_repository_and_path()
    {
        var id = DocumentId.For(WorkspaceA, RepoA, "docs/a.md");

        Assert.NotEqual(id, DocumentId.For(WorkspaceB, RepoA, "docs/a.md"));
        Assert.NotEqual(id, DocumentId.For(WorkspaceA, RepoB, "docs/a.md"));
        Assert.NotEqual(id, DocumentId.For(WorkspaceA, RepoA, "docs/b.md"));
    }

    [Fact]
    public void Section_id_is_stable_per_document_and_ordinal_and_differs_otherwise()
    {
        var document = DocumentId.For(WorkspaceA, RepoA, "docs/a.md");
        var otherDocument = DocumentId.For(WorkspaceA, RepoA, "docs/b.md");
        var id = SectionId.For(document, 3);

        Assert.Equal(id, SectionId.For(document, 3));
        Assert.NotEqual(id, SectionId.For(document, 4));
        Assert.NotEqual(id, SectionId.For(otherDocument, 3));
    }
}

using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests;

public sealed class DeterministicIdTests
{
    private static readonly RepositoryId RepoA = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly RepositoryId RepoB = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));

    [Fact]
    public void FileId_is_stable_for_same_repo_and_path() =>
        Assert.Equal(FileId.For(RepoA, "src/A.cs"), FileId.For(RepoA, "src/A.cs"));

    [Fact]
    public void FileId_ignores_path_separator_style_and_leading_slash() =>
        Assert.Equal(FileId.For(RepoA, "src/A.cs"), FileId.For(RepoA, "\\src\\A.cs"));

    [Fact]
    public void FileId_differs_across_repositories() =>
        Assert.NotEqual(FileId.For(RepoA, "src/A.cs"), FileId.For(RepoB, "src/A.cs"));

    [Fact]
    public void SymbolId_differs_by_key_and_repository()
    {
        var id = SymbolId.For(RepoA, "T:Payments.PaymentService");
        Assert.Equal(id, SymbolId.For(RepoA, "T:Payments.PaymentService"));
        Assert.NotEqual(id, SymbolId.For(RepoA, "T:Payments.FeePolicy"));
        Assert.NotEqual(id, SymbolId.For(RepoB, "T:Payments.PaymentService"));
    }

    [Fact]
    public void Different_id_kinds_never_collide_for_the_same_parts() =>
        Assert.NotEqual(FileId.For(RepoA, "x").Value, SymbolId.For(RepoA, "x").Value);

    [Fact]
    public void Parts_cannot_be_shifted_across_boundaries() =>
        Assert.NotEqual(DeterministicId.From("k", "ab", "c"), DeterministicId.From("k", "a", "bc"));

    [Fact]
    public void RelationshipId_distinguishes_type_and_target()
    {
        var source = Guid.NewGuid();
        var target = Guid.NewGuid();
        var calls = RelationshipId.For(EntityKind.Symbol, source, RelationshipType.Calls, EntityKind.Symbol, target, null);

        Assert.Equal(calls, RelationshipId.For(EntityKind.Symbol, source, RelationshipType.Calls, EntityKind.Symbol, target, null));
        Assert.NotEqual(calls, RelationshipId.For(EntityKind.Symbol, source, RelationshipType.References, EntityKind.Symbol, target, null));
        Assert.NotEqual(calls, RelationshipId.For(EntityKind.Symbol, source, RelationshipType.Calls, null, null, "M:System.Console.WriteLine"));
    }
}

using CodebaseIntelligence.Infrastructure.Registration;

namespace CodebaseIntelligence.UnitTests;

public sealed class RepositoryLocationValidatorTests
{
    private static readonly string[] Allowed = ["/srv/repos"];

    [Fact]
    public void Allow_list_matches_directory_boundary()
    {
        Assert.Null(RepositoryLocationValidator.Validate("/srv/repos/a", Allowed));
        Assert.NotNull(RepositoryLocationValidator.Validate("/srv/repos-evil/a", Allowed));
        Assert.NotNull(RepositoryLocationValidator.Validate("/srv/repos/../x", Allowed));
    }

    [Fact]
    public void Public_urls_are_allowed_with_empty_allow_list()
    {
        Assert.Null(RepositoryLocationValidator.Validate("https://host/r.git", []));
    }

    [Fact]
    public void Local_path_requires_allow_list_entry()
    {
        Assert.NotNull(RepositoryLocationValidator.Validate("/srv/repos/a", []));
    }

    [Theory]
    [InlineData("-oProxy")]
    [InlineData("ext::sh -c x")]
    [InlineData("file:///x")]
    [InlineData("git@host:r")]
    [InlineData("relative/path")]
    public void Disallowed_location_forms_are_rejected(string location) =>
        Assert.NotNull(RepositoryLocationValidator.Validate(location, Allowed));
}

using CodebaseIntelligence.Connectors.Jira;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Jira;

public sealed class JiraOptionsTests
{
    private static Dictionary<string, string?> Valid() => new()
    {
        ["Jira:Enabled"] = "true",
        ["Jira:SiteUrl"] = "https://example.atlassian.net",
        ["Jira:Email"] = "a@b.c",
        ["Jira:ApiToken"] = "token",
        ["Jira:ProjectKeys:0"] = "PAY",
        ["Jira:AcceptanceCriteriaFieldId"] = "customfield_10042",
        ["Jira:WorkspaceId"] = "5f0f1c64-6d3c-4d0e-9a7f-0c5f1b6a8f10",
    };

    private static void Validate(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddLogging();
        services.AddJiraConnector(configuration);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IStartupValidator>().Validate();
    }

    [Fact]
    public void Valid_options_pass()
    {
        Validate(Valid());
    }

    [Fact]
    public void Disabled_connector_does_not_validate_empty_settings()
    {
        Validate(new Dictionary<string, string?> { ["Jira:Enabled"] = "false" });
    }

    [Theory]
    [InlineData("Jira:SiteUrl", "")]
    [InlineData("Jira:SiteUrl", "http://example.atlassian.net")]
    [InlineData("Jira:SiteUrl", "not a url")]
    [InlineData("Jira:Email", "")]
    [InlineData("Jira:ApiToken", "")]
    [InlineData("Jira:ProjectKeys:0", "")]
    [InlineData("Jira:AcceptanceCriteriaFieldId", "")]
    [InlineData("Jira:WorkspaceId", "")]
    [InlineData("Jira:WorkspaceId", "00000000-0000-0000-0000-000000000000")]
    public void Invalid_setting_fails_startup_validation(string key, string value)
    {
        var values = Valid();
        values[key] = value;

        Assert.Throws<OptionsValidationException>(() => Validate(values));
    }

    [Fact]
    public void Empty_project_key_list_fails_startup_validation()
    {
        var values = Valid();
        values.Remove("Jira:ProjectKeys:0");

        Assert.Throws<OptionsValidationException>(() => Validate(values));
    }

    [Fact]
    public void Validation_message_does_not_contain_the_token()
    {
        var values = Valid();
        values["Jira:SiteUrl"] = "";
        values["Jira:ApiToken"] = JiraFixtures.Token;

        var ex = Assert.Throws<OptionsValidationException>(() => Validate(values));

        Assert.DoesNotContain(JiraFixtures.Token, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Connector_project_references_only_domain_and_application()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CodebaseIntelligence.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        var csproj = Path.Combine(dir.FullName, "src", "CodebaseIntelligence.Connectors.Jira", "CodebaseIntelligence.Connectors.Jira.csproj");
        var references = System.Xml.Linq.XDocument.Load(csproj)
            .Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(((string?)e.Attribute("Include") ?? string.Empty).Replace('\\', '/')))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(["CodebaseIntelligence.Application", "CodebaseIntelligence.Domain"], references);
        Assert.Contains("CodebaseIntelligence.Connectors.Jira", File.ReadAllText(Path.Combine(dir.FullName, "CodebaseIntelligence.slnx")), StringComparison.Ordinal);
    }
}

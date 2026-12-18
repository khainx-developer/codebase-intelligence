using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using CodebaseIntelligence.Connectors.Documents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Documents;

public sealed class DocumentOptionsTests : IDisposable
{
    private const string Root = "{root}";
    private const string Remove = "<remove>";
    private const string FileMarker = "FILE-CONTENT-MARKER-7d2c";

    private const string Workspace = "5f0f1c64-6d3c-4d0e-9a7f-0c5f1b6a8f10";
    private const string Repository = "0a8e2c1b-3b7e-4d55-8f2d-6a9f4c1e7b20";

    private readonly string _root = Directory.CreateTempSubdirectory("document-options-").FullName;

    public DocumentOptionsTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "docs"));
        File.WriteAllText(Path.Combine(_root, "docs", "a.md"), FileMarker);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private Dictionary<string, string?> Valid() => new()
    {
        ["Documents:Enabled"] = "true",
        ["Documents:WorkspaceId"] = Workspace,
        ["Documents:RepositoryId"] = Repository,
        ["Documents:RepositoryRoot"] = _root,
        ["Documents:Paths:0"] = "docs",
        ["Documents:Paths:1"] = "docs/a.md",
    };

    private static void Validate(Dictionary<string, string?> values)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        var services = new ServiceCollection();
        services.AddDocumentConnector(configuration);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IStartupValidator>().Validate();
    }

    private static string SolutionDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CodebaseIntelligence.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return dir.FullName;
    }

    [Fact]
    public void Valid_options_pass()
    {
        // The existing subdirectory ("docs") and the existing file ("docs/a.md") are both configured paths.
        Validate(Valid());
    }

    [Fact]
    public void Disabled_connector_does_not_validate_empty_settings()
    {
        Validate(new Dictionary<string, string?> { ["Documents:Enabled"] = "false" });
    }

    [Theory]
    [InlineData("Documents:WorkspaceId", "")]
    [InlineData("Documents:WorkspaceId", "00000000-0000-0000-0000-000000000000")]
    [InlineData("Documents:WorkspaceId", Remove)]
    [InlineData("Documents:RepositoryId", "")]
    [InlineData("Documents:RepositoryId", "00000000-0000-0000-0000-000000000000")]
    [InlineData("Documents:RepositoryRoot", "")]
    [InlineData("Documents:RepositoryRoot", Remove)]
    [InlineData("Documents:RepositoryRoot", "relative/dir")]
    [InlineData("Documents:RepositoryRoot", Root + "/does-not-exist")]
    [InlineData("Documents:RepositoryRoot", Root + "/docs/a.md")]
    [InlineData("Documents:Paths", Remove)]
    [InlineData("Documents:Paths:0", "")]
    [InlineData("Documents:Paths:0", "   ")]
    [InlineData("Documents:Paths:0", "../docs")]
    [InlineData("Documents:Paths:0", "docs/../docs")]
    [InlineData("Documents:Paths:0", "docs\\..\\docs")]
    [InlineData("Documents:Paths:0", ".. /docs")]
    [InlineData("Documents:Paths:0", Root + "/docs")]
    [InlineData("Documents:Paths:0", "/docs")]
    [InlineData("Documents:Paths:0", "docs/missing.md")]
    [InlineData("Documents:MaxFileBytes", "0")]
    [InlineData("Documents:MaxFilesPerRun", "0")]
    [InlineData("Documents:MaxTotalBytes", "0")]
    public void Invalid_setting_fails_startup_validation(string key, string value)
    {
        var values = Valid();
        if (key == "Documents:Paths" && value == Remove)
        {
            values.Remove("Documents:Paths:0");
            values.Remove("Documents:Paths:1");
        }
        else if (value == Remove)
        {
            values.Remove(key);
        }
        else
        {
            values[key] = value.Replace(Root, _root, StringComparison.Ordinal);
        }

        var ex = Assert.Throws<OptionsValidationException>(() => Validate(values));

        Assert.DoesNotContain(FileMarker, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_failure_is_reported_together()
    {
        var values = Valid();
        values["Documents:WorkspaceId"] = "";
        values["Documents:RepositoryId"] = "";
        values["Documents:MaxFileBytes"] = "0";

        var ex = Assert.Throws<OptionsValidationException>(() => Validate(values));

        Assert.Equal(3, ex.Failures.Count());
    }

    [Fact]
    public void Containment_check_is_separator_aware()
    {
        var root = Path.Combine(_root, "docs");

        Assert.True(DocumentOptionsValidator.IsInside(root, root));
        Assert.True(DocumentOptionsValidator.IsInside(root, Path.Combine(root, "a.md")));
        Assert.False(DocumentOptionsValidator.IsInside(root, root + "-evil"));
        Assert.False(DocumentOptionsValidator.IsInside(root, Path.Combine(root + "-evil", "a.md")));
        Assert.False(DocumentOptionsValidator.IsInside(root, _root));
    }

    [Fact]
    public void Options_type_has_no_credential_property()
    {
        string[] forbidden = ["token", "password", "secret", "credential", "apikey", "key"];

        var names = typeof(DocumentOptions)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name)
            .Where(n => n != nameof(DocumentOptions.RepositoryId))
            .ToList();

        Assert.NotEmpty(names);
        foreach (var name in names)
        {
            foreach (var word in forbidden)
            {
                Assert.DoesNotContain(word, name, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public void Appsettings_documents_section_holds_no_secrets()
    {
        string[] forbidden = ["token", "password", "secret", "credential", "apikey"];
        var src = Path.Combine(SolutionDirectory(), "src");
        var separators = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
        var parseOptions = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        var files = Directory.EnumerateFiles(src, "appsettings*.json", SearchOption.AllDirectories)
            .Where(f => !Path.GetRelativePath(src, f).Split(separators).Any(s => s is "bin" or "obj"))
            .ToList();

        var workerFile = Path.Combine(src, "CodebaseIntelligence.Worker", "appsettings.json");
        Assert.Contains(workerFile, files);

        static IEnumerable<string> Keys(JsonElement element) => element.ValueKind switch
        {
            JsonValueKind.Object => element.EnumerateObject().SelectMany(p => Keys(p.Value).Prepend(p.Name)),
            JsonValueKind.Array => element.EnumerateArray().SelectMany(Keys),
            _ => [],
        };

        var offending = new List<string>();
        var enabledInWorker = default(JsonElement);
        foreach (var file in files)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file), parseOptions);
            var documents = json.RootElement.EnumerateObject()
                .Where(p => string.Equals(p.Name, DocumentOptions.SectionName, StringComparison.OrdinalIgnoreCase))
                .Select(p => p.Value.Clone())
                .ToList();

            offending.AddRange(documents
                .SelectMany(Keys)
                .Where(key => forbidden.Any(word => key.Contains(word, StringComparison.OrdinalIgnoreCase)))
                .Select(key => $"{Path.GetFileName(file)}: {key}"));

            if (file == workerFile)
            {
                enabledInWorker = Assert.Single(documents).GetProperty(nameof(DocumentOptions.Enabled));
            }
        }

        Assert.Empty(offending);
        Assert.Equal(JsonValueKind.False, enabledInWorker.ValueKind);
    }

    [Fact]
    public void Connector_project_references_only_domain_and_application()
    {
        var solution = SolutionDirectory();
        var documents = XDocument.Load(Path.Combine(solution, "src", "CodebaseIntelligence.Connectors.Documents", "CodebaseIntelligence.Connectors.Documents.csproj"));
        var jira = XDocument.Load(Path.Combine(solution, "src", "CodebaseIntelligence.Connectors.Jira", "CodebaseIntelligence.Connectors.Jira.csproj"));

        var references = documents
            .Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(((string?)e.Attribute("Include") ?? string.Empty).Replace('\\', '/')))
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(["CodebaseIntelligence.Application", "CodebaseIntelligence.Domain"], references);

        static List<string?> Packages(XDocument project) => project
            .Descendants("PackageReference")
            .Select(e => (string?)e.Attribute("Include"))
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.Equal(3, Packages(jira).Count);
        Assert.Equal(Packages(jira), Packages(documents));

        Assert.Contains("CodebaseIntelligence.Connectors.Documents", File.ReadAllText(Path.Combine(solution, "CodebaseIntelligence.slnx")), StringComparison.Ordinal);
    }
}

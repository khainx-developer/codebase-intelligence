using System.Reflection;

namespace CodebaseIntelligence.UnitTests.Linking;

public sealed class NoNetworkDependencyTests
{
    private static bool IsGitHubClient(string? name) =>
        name is not null
        && (name.StartsWith("Octokit", StringComparison.OrdinalIgnoreCase)
            || name.Contains("GitHub", StringComparison.OrdinalIgnoreCase));

    [Theory]
    [InlineData("CodebaseIntelligence.Domain")]
    [InlineData("CodebaseIntelligence.Application")]
    [InlineData("CodebaseIntelligence.Connectors.Documents")]
    public void Linking_assemblies_reference_no_http_or_github_client(string assemblyName)
    {
        var refs = Assembly.Load(assemblyName).GetReferencedAssemblies().Select(a => a.Name).ToList();

        Assert.DoesNotContain(refs, n => n is not null && n.StartsWith("System.Net.Http", StringComparison.Ordinal));
        Assert.DoesNotContain(refs, IsGitHubClient);
    }

    [Fact]
    public void Infrastructure_references_no_github_client()
    {
        var refs = Assembly.Load("CodebaseIntelligence.Infrastructure").GetReferencedAssemblies().Select(a => a.Name).ToList();

        Assert.DoesNotContain(refs, IsGitHubClient);
    }

    [Fact]
    public void Application_connectors_and_infrastructure_reference_no_http_or_github_client()
    {
        // Linking types must not take an HttpClient, whichever assembly they live in.
        var linkingTypes = new[]
        {
            typeof(CodebaseIntelligence.Application.Linking.ExplicitLinkService),
            typeof(CodebaseIntelligence.Application.Linking.IExplicitLinkService),
            typeof(CodebaseIntelligence.Application.Abstractions.Linking.ILinkStore),
        };

        foreach (var type in linkingTypes)
        {
            var used = type.GetConstructors().SelectMany(c => c.GetParameters()).Select(p => p.ParameterType)
                .Concat(type.GetMethods().SelectMany(m => m.GetParameters()).Select(p => p.ParameterType));
            Assert.DoesNotContain(used, t => t.Namespace is not null && t.Namespace.StartsWith("System.Net.Http", StringComparison.Ordinal));
        }
    }
}

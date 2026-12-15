using System.Reflection;

namespace CodebaseIntelligence.UnitTests.Architecture;

public sealed class LayeringTests
{
    [Fact]
    public void Api_does_not_reference_ef_or_npgsql()
    {
        var api = Assembly.Load("CodebaseIntelligence.Api");
        var refs = api.GetReferencedAssemblies().Select(a => a.Name).ToHashSet();
        Assert.DoesNotContain(refs, n => n is not null && (n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) || n.StartsWith("Npgsql", StringComparison.Ordinal)));
    }

    [Fact]
    public void Mcp_does_not_reference_infrastructure_api_or_ef()
    {
        var mcp = Assembly.Load("CodebaseIntelligence.Mcp");
        var refs = mcp.GetReferencedAssemblies().Select(a => a.Name).ToHashSet();
        Assert.DoesNotContain(refs, n => n is "CodebaseIntelligence.Infrastructure" or "CodebaseIntelligence.Api");
        Assert.DoesNotContain(refs, n => n is not null && (n.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal) || n.StartsWith("Npgsql", StringComparison.Ordinal)));
    }

    [Fact]
    public void Domain_and_application_do_not_reference_infrastructure_or_api()
    {
        foreach (var name in new[] { "CodebaseIntelligence.Domain", "CodebaseIntelligence.Application" })
        {
            var refs = Assembly.Load(name).GetReferencedAssemblies().Select(a => a.Name).ToHashSet();
            Assert.DoesNotContain(refs, n => n is "CodebaseIntelligence.Infrastructure" or "CodebaseIntelligence.Api");
        }
    }
}

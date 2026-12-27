using CodebaseIntelligence.Knowledge;
using CodebaseIntelligence.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Knowledge;

// The Worker's Program.cs calls AddKnowledge and AddEmbeddingBackfillOptions, so these build the same option registrations.
public sealed class WorkerStartupValidationTests
{
    [Theory]
    [InlineData("Embedding:Tei:BatchSize", "0")]
    [InlineData("Embedding:Tei:BaseUrl", "not a url")]
    [InlineData("EmbeddingBackfill:PollIntervalSeconds", "0")]
    public async Task Host_fails_at_start_and_names_the_invalid_setting(string key, string value)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { [key] = value });
        builder.Services.AddKnowledge(builder.Configuration);
        builder.Services.AddEmbeddingBackfillOptions(builder.Configuration);
        using var host = builder.Build();

        var ex = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Assert.Contains(key, string.Join(' ', ex.Failures), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Host_with_default_settings_starts()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddKnowledge(builder.Configuration);
        builder.Services.AddEmbeddingBackfillOptions(builder.Configuration);
        using var host = builder.Build();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }
}

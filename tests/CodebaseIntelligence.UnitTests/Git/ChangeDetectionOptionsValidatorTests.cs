using CodebaseIntelligence.Ingestion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Git;

public sealed class ChangeDetectionOptionsValidatorTests
{
    private readonly ChangeDetectionOptionsValidator _validator = new();

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void Non_positive_poll_interval_fails(int minutes) =>
        Assert.False(_validator.Validate(null, new ChangeDetectionOptions { PollInterval = TimeSpan.FromMinutes(minutes) }).Succeeded);

    [Fact]
    public void Five_minutes_succeeds() =>
        Assert.True(_validator.Validate(null, new ChangeDetectionOptions { PollInterval = TimeSpan.FromMinutes(5) }).Succeeded);

    [Fact]
    public void Defaults_are_five_minutes_and_500_commits()
    {
        var options = new ChangeDetectionOptions();
        Assert.Equal(TimeSpan.FromMinutes(5), options.PollInterval);
        Assert.Equal(500, options.MaxCommitsPerRun);
        Assert.True(_validator.Validate(null, options).Succeeded);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_max_commits_fails(int max) =>
        Assert.False(_validator.Validate(null, new ChangeDetectionOptions { MaxCommitsPerRun = max }).Succeeded);

    [Fact]
    public async Task Host_start_fails_on_invalid_poll_interval()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Git:MirrorRoot"] = "m",
            ["Git:WorkRoot"] = "w",
            ["ChangeDetection:PollInterval"] = "00:00:00",
        });
        builder.Services.AddIngestion(builder.Configuration);
        using var host = builder.Build();

        await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }
}

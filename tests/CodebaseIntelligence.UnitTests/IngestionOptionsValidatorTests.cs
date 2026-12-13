using CodebaseIntelligence.Ingestion;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests;

public sealed class IngestionOptionsValidatorTests
{
    private readonly IngestionOptionsValidator _validator = new();

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public void MaxAttempts_out_of_range_fails(int maxAttempts) =>
        Assert.False(_validator.Validate(null, new IngestionOptions { MaxAttempts = maxAttempts }).Succeeded);

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    public void MaxAttempts_in_range_succeeds(int maxAttempts) =>
        Assert.True(_validator.Validate(null, new IngestionOptions { MaxAttempts = maxAttempts }).Succeeded);

    [Fact]
    public void Defaults_are_valid() =>
        Assert.True(_validator.Validate(null, new IngestionOptions()).Succeeded);

    [Fact]
    public void Zero_retry_base_delay_fails() =>
        Assert.False(_validator.Validate(null, new IngestionOptions { RetryBaseDelay = TimeSpan.Zero }).Succeeded);

    [Fact]
    public void Max_delay_below_base_fails() =>
        Assert.False(_validator.Validate(
            null,
            new IngestionOptions { RetryBaseDelay = TimeSpan.FromSeconds(5), RetryMaxDelay = TimeSpan.FromSeconds(1) })
            .Succeeded);
}

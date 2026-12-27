using CodebaseIntelligence.IntegrationTests.Support;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class ApiStartupValidationTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("Embedding:Tei:BatchSize", "0", "Embedding:Tei:BatchSize")]
    [InlineData("Embedding:Tei:BaseUrl", "not a url", "Embedding:Tei:BaseUrl")]
    [InlineData("Embedding:Tei:MaxInputChars", "-5", "Embedding:Tei:MaxInputChars")]
    public async Task Api_host_fails_at_start_and_names_the_invalid_setting(string key, string value, string expectedSetting)
    {
        await using var invalid = factory.WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var ex = Assert.ThrowsAny<Exception>(() => invalid.CreateClient());

        var validation = Flatten(ex).OfType<OptionsValidationException>().First();
        Assert.Contains(expectedSetting, string.Join(' ', validation.Failures), StringComparison.Ordinal);
    }

    private static IEnumerable<Exception> Flatten(Exception ex)
    {
        for (var current = ex; current is not null; current = current.InnerException!)
        {
            yield return current;
            if (current is AggregateException agg)
            {
                foreach (var inner in agg.InnerExceptions.SelectMany(Flatten))
                {
                    yield return inner;
                }
            }

            if (current.InnerException is null)
            {
                yield break;
            }
        }
    }
}

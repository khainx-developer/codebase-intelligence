using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Knowledge.Embedding;

internal sealed class EmbeddingOptionsValidator : IValidateOptions<EmbeddingOptions>
{
    public ValidateOptionsResult Validate(string? name, EmbeddingOptions options)
    {
        var failures = new List<string>();
        var tei = options.Tei;

        if (options.IsTei && string.IsNullOrWhiteSpace(tei.BaseUrl))
        {
            failures.Add("Embedding:Tei:BaseUrl is required when Embedding:Provider is tei.");
        }

        if (options.IsTei && string.IsNullOrWhiteSpace(tei.Model))
        {
            failures.Add("Embedding:Tei:Model is required when Embedding:Provider is tei.");
        }

        if (!string.IsNullOrWhiteSpace(tei.BaseUrl)
            && !(Uri.TryCreate(tei.BaseUrl, UriKind.Absolute, out var uri)
                 && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)))
        {
            failures.Add("Embedding:Tei:BaseUrl must be an absolute http or https URL.");
        }

        if (tei.BatchSize <= 0)
        {
            failures.Add("Embedding:Tei:BatchSize must be greater than 0");
        }

        if (tei.MaxInputChars <= 0)
        {
            failures.Add("Embedding:Tei:MaxInputChars must be greater than 0");
        }

        if (tei.TimeoutSeconds <= 0)
        {
            failures.Add("Embedding:Tei:TimeoutSeconds must be greater than 0");
        }

        if (tei.MinVectorSimilarity is < 0 or > 1)
        {
            failures.Add("Embedding:Tei:MinVectorSimilarity must be between 0 and 1");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

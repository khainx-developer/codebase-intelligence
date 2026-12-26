using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Ingestion;

internal sealed class ChangeDetectionOptionsValidator : IValidateOptions<ChangeDetectionOptions>
{
    public ValidateOptionsResult Validate(string? name, ChangeDetectionOptions options)
    {
        if (options.PollInterval <= TimeSpan.Zero)
        {
            return ValidateOptionsResult.Fail("ChangeDetection:PollInterval must be positive.");
        }

        if (options.MaxCommitsPerRun <= 0)
        {
            return ValidateOptionsResult.Fail("ChangeDetection:MaxCommitsPerRun must be positive.");
        }

        return ValidateOptionsResult.Success;
    }
}

using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Ingestion;

internal sealed class IngestionOptionsValidator : IValidateOptions<IngestionOptions>
{
    public ValidateOptionsResult Validate(string? name, IngestionOptions options)
    {
        if (options.MaxAttempts is < 1 or > 10)
        {
            return ValidateOptionsResult.Fail("MaxAttempts must be between 1 and 10.");
        }

        if (options.BatchSize <= 0)
        {
            return ValidateOptionsResult.Fail("BatchSize must be positive.");
        }

        if (options.PollInterval <= TimeSpan.Zero)
        {
            return ValidateOptionsResult.Fail("PollInterval must be positive.");
        }

        if (options.LeaseTimeout <= TimeSpan.Zero)
        {
            return ValidateOptionsResult.Fail("LeaseTimeout must be positive.");
        }

        if (options.RetryBaseDelay <= TimeSpan.Zero)
        {
            return ValidateOptionsResult.Fail("RetryBaseDelay must be positive.");
        }

        if (options.RetryMaxDelay < options.RetryBaseDelay)
        {
            return ValidateOptionsResult.Fail("RetryMaxDelay must be greater than or equal to RetryBaseDelay.");
        }

        return ValidateOptionsResult.Success;
    }
}

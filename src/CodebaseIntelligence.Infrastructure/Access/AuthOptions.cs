using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Infrastructure.Access;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    [Required]
    [MinLength(64)]
    [MaxLength(64)]
    public string AdminKeyHash { get; init; } = string.Empty;
}

internal sealed class AuthOptionsValidator : IValidateOptions<AuthOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthOptions options)
    {
        if (options.AdminKeyHash.Length != 64
            || !options.AdminKeyHash.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F'))
        {
            return ValidateOptionsResult.Fail("Auth:AdminKeyHash must be 64 hexadecimal characters.");
        }

        return ValidateOptionsResult.Success;
    }
}

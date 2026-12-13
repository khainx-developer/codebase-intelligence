namespace CodebaseIntelligence.Infrastructure.Registration;

public sealed class RegistrationOptions
{
    public const string SectionName = "Registration";

    public string[] AllowedLocalRoots { get; init; } = [];
}

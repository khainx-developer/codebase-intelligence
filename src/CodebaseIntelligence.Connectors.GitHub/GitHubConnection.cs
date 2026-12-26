namespace CodebaseIntelligence.Connectors.GitHub;

/// <summary>One GitHub repository and the token that reads it. The token is never printed: <see cref="ToString"/> redacts it.</summary>
public sealed record GitHubConnection(Uri BaseUrl, string Owner, string Name, string Token)
{
    public static readonly Uri PublicApi = new("https://api.github.com/");

    public override string ToString() => $"GitHubConnection {{ BaseUrl = {BaseUrl}, Owner = {Owner}, Name = {Name}, Token = <redacted> }}";
}

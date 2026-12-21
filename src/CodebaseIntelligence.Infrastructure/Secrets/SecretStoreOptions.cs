namespace CodebaseIntelligence.Infrastructure.Secrets;

public sealed class SecretStoreOptions
{
    public const string SectionName = "Secrets";

    /// <summary>Folder that holds the encrypted secret file. Keep it outside the repository.</summary>
    public string RootPath { get; set; } = "./data/secrets";
}

namespace CodebaseIntelligence.Connectors.Documents;

public sealed class DocumentOptions
{
    public const string SectionName = "Documents";

    public bool Enabled { get; set; }

    /// <summary>Workspace that owns the ingested documents.</summary>
    public string WorkspaceId { get; set; } = string.Empty;

    /// <summary>Repository the documents belong to; every stored document carries it.</summary>
    public string RepositoryId { get; set; } = string.Empty;

    /// <summary>Absolute local directory; <see cref="Paths"/> and stored source paths are relative to it.</summary>
    public string RepositoryRoot { get; set; } = string.Empty;

    /// <summary>Directories or single <c>.md</c> files, relative to <see cref="RepositoryRoot"/>.</summary>
    public List<string> Paths { get; set; } = [];

    public long MaxFileBytes { get; set; } = 1_048_576;

    public int MaxFilesPerRun { get; set; } = 5_000;

    /// <summary>Bounds the memory one run holds, because all snapshots are saved in a single transaction.</summary>
    public long MaxTotalBytes { get; set; } = 67_108_864;
}

using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Knowledge.Indexing;

internal sealed class ChunkingOptions
{
    public const string SectionName = "Chunking";

    [Range(256, 65536)]
    public int MaxChunkChars { get; init; } = 8000;
}

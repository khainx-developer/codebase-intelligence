using System.ComponentModel.DataAnnotations;

namespace CodebaseIntelligence.Knowledge.Indexing;

internal sealed class ChunkingOptions
{
    public const string SectionName = "Chunking";

    [Range(256, 65536)]
    public int MaxChunkChars { get; init; } = 8000;

    // A 512-token model cannot read the 8000-char default, so chunks are cut smaller when it is the provider.
    public const int TeiMaxChunkChars = 1500;

    public int EffectiveMaxChunkChars(bool teiProvider) =>
        teiProvider ? Math.Min(MaxChunkChars, TeiMaxChunkChars) : MaxChunkChars;
}

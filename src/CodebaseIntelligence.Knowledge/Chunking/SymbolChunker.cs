using System.Security.Cryptography;
using System.Text;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;

namespace CodebaseIntelligence.Knowledge.Chunking;

public static class SymbolChunker
{
    private static readonly HashSet<SymbolKind> Included = new()
    {
        SymbolKind.Class,
        SymbolKind.Interface,
        SymbolKind.Struct,
        SymbolKind.Enum,
        SymbolKind.Record,
        SymbolKind.Function,
        SymbolKind.Method,
        SymbolKind.Constructor,
        SymbolKind.Property,
        SymbolKind.Field,
        SymbolKind.Endpoint,
        SymbolKind.Test,
    };

    public static IReadOnlyList<SourceChunk> Chunk(
        WorkspaceId workspaceId,
        RepositoryId repositoryId,
        long version,
        string commitSha,
        IReadOnlyList<ChunkableSymbol> symbols,
        Func<string, string[]> readLines,
        int maxChars)
    {
        var chunks = new List<SourceChunk>();
        foreach (var sym in symbols.Where(s => Included.Contains(s.Kind)))
        {
            var lines = readLines(sym.Path);
            // An artifact shorter than the stored evidence cannot be chunked with matching provenance;
            // skip rather than emit a chunk whose end line disagrees with the symbol's evidence.
            if (lines.Length < sym.EndLine)
            {
                continue;
            }

            var startIdx = Math.Max(0, sym.StartLine - 1);
            var endIdx = sym.EndLine - 1;
            if (startIdx > endIdx)
            {
                continue;
            }

            var span = lines.AsSpan(startIdx, endIdx - startIdx + 1).ToArray();
            var lineCount = endIdx - startIdx + 1;
            if (lineCount < 1)
            {
                continue;
            }

            foreach (var part in ChunkSplitter.Split(sym.StartLine, span, maxChars))
            {
                var text = part.Text;
                var chunkId = ChunkId.For(repositoryId, ChunkKind.Symbol, sym.Id.Value.ToString(), null, part.PartIndex);
                chunks.Add(new SourceChunk
                {
                    Id = chunkId,
                    WorkspaceId = workspaceId,
                    RepositoryId = repositoryId,
                    Kind = ChunkKind.Symbol,
                    SymbolId = sym.Id,
                    FileId = sym.FileId,
                    Path = sym.Path,
                    Language = sym.Language.ToString(),
                    HeadingPath = null,
                    PartIndex = part.PartIndex,
                    StartLine = part.StartLine,
                    EndLine = part.EndLine,
                    CommitSha = commitSha,
                    Text = text,
                    ContentHash = Hash(text),
                    TokenEstimate = EstimateTokens(text),
                    ValidFromVersion = version,
                    ValidToVersion = null,
                    LastSeenVersion = version,
                });
            }
        }

        return chunks;
    }

    internal static string Hash(string text)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(Encoding.UTF8.GetBytes(text), hash);
        return Convert.ToHexStringLower(hash);
    }

    internal static int EstimateTokens(string text) =>
        Math.Max(1, (text.Length + RetrievalLimits.CharsPerToken - 1) / RetrievalLimits.CharsPerToken);
}

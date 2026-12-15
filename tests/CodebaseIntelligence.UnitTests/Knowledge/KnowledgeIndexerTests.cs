using System.Text;
using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;
using CodebaseIntelligence.Knowledge.Indexing;
using CodebaseIntelligence.Knowledge.Summaries;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class KnowledgeIndexerTests
{
    private static readonly WorkspaceId Workspace = new(Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
    private static readonly RepositoryId Repository = new(Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
    private static readonly FileId File = new(Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"));
    private static readonly SymbolId Symbol = new(Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"));

    [Fact]
    public async Task Pem_key_split_across_chunks_never_reaches_store_or_embedding()
    {
        const string fileHash = "eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee";
        var pem = string.Join('\n',
            "-----BEGIN RSA PRIVATE KEY-----",
            "MIIEBODYLINEONEXXXXXXXXXXXXXXXXXX",
            "MIIEBODYLINETWOXXXXXXXXXXXXXXXXXX",
            "MIIEBODYLINETHREEXXXXXXXXXXXXXXX",
            "-----END RSA PRIVATE KEY-----");
        var store = new FakeStore();
        var embedding = new FakeEmbedding();
        var indexer = new KnowledgeIndexer(
            store,
            embedding,
            new CodebaseIntelligence.Knowledge.Redaction.SecretRedactor(),
            new FakeSummaries(),
            new SummaryDraftValidator(),
            new FakeInterpretations(),
            new FakeArtifacts(fileHash, pem),
            Options.Create(new ChunkingOptions { MaxChunkChars = 60 }),
            TimeProvider.System,
            NullLogger<KnowledgeIndexer>.Instance);
        store.Symbols =
        [
            new(Symbol, SymbolKind.Class, "Keys", "App.Keys", File, "Keys.cs", "sha", 1, 5, fileHash),
        ];

        await indexer.IndexRepositoryAsync(new RepositoryToIndex(Workspace, Repository, 7, "sha"), CancellationToken.None);

        Assert.True(pem.Length > 60, "the raw key must exceed the chunk limit so the old split-then-redact order would break it");
        Assert.All(store.UpsertedChunks, c => Assert.DoesNotContain("MIIEBODY", c.Text, StringComparison.Ordinal));
        Assert.All(embedding.Seen, t => Assert.DoesNotContain("MIIEBODY", t, StringComparison.Ordinal));
    }

    [Fact]
    public async Task IndexRepositoryAsync_redacts_chunks_and_upserts_valid_summaries()
    {
        const string fileHash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        var store = new FakeStore();
        var artifacts = new FakeArtifacts(fileHash, "public\napi_key: leakedsecretvalue12345");
        var redactor = new CapturingRedactor();
        var summaries = new FakeSummaries();
        var interpretations = new FakeInterpretations();
        var indexer = new KnowledgeIndexer(
            store,
            new FakeEmbedding(),
            redactor,
            summaries,
            new SummaryDraftValidator(),
            interpretations,
            artifacts,
            Options.Create(new ChunkingOptions { MaxChunkChars = 8000 }),
            TimeProvider.System,
            NullLogger<KnowledgeIndexer>.Instance);

        store.Symbols =
        [
            new(Symbol, SymbolKind.Class, "Svc", "App.Svc", File, "App.cs", "sha", 1, 2, fileHash),
        ];
        summaries.Drafts =
        [
            new(
                InterpretationSubjectKind.Repository,
                null,
                "m",
                "p",
                "1",
                "h",
                "ok",
                "{}",
                [new EvidenceRef(Repository, "sha", "App.cs", 1, 2)]),
            new(
                InterpretationSubjectKind.Module,
                Symbol,
                "m",
                "p",
                "1",
                "h2",
                " ",
                "{}",
                []),
        ];

        await indexer.IndexRepositoryAsync(new RepositoryToIndex(Workspace, Repository, 7, "sha"), CancellationToken.None);

        Assert.NotEmpty(store.UpsertedChunks);
        Assert.True(redactor.WasCalled);
        Assert.DoesNotContain("leakedsecretvalue12345", store.UpsertedChunks[0].Text, StringComparison.Ordinal);
        Assert.Single(interpretations.Upserted);
    }

    private sealed class FakeStore : IKnowledgeIndexStore
    {
        public IReadOnlyList<ChunkableSymbol> Symbols { get; set; } = [];
        public List<SourceChunk> UpsertedChunks { get; private set; } = [];

        public Task<IReadOnlyList<RepositoryToIndex>> FindRepositoriesNeedingIndexAsync(CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<ChunkableSymbol>> GetChunkableSymbolsAsync(RepositoryId repo, long publishedVersion, CancellationToken ct) =>
            Task.FromResult(Symbols);

        public Task<IReadOnlyList<ChunkableFile>> GetMarkdownFilesAsync(RepositoryId repo, long publishedVersion, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ChunkableFile>>([]);

        public Task UpsertChunksAsync(RepositoryId repo, long version, IReadOnlyList<SourceChunk> chunks, CancellationToken ct)
        {
            UpsertedChunks = chunks.ToList();
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ChunkId>> FindChunksNeedingEmbeddingAsync(RepositoryId repo, string model, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ChunkId>>([]);

        public Task UpsertEmbeddingsAsync(IReadOnlyList<ChunkEmbeddingWrite> rows, int dimension, CancellationToken ct) =>
            Task.CompletedTask;
    }

    private sealed class FakeArtifacts(string hash, string content) : IArtifactStore
    {
        public Task<ArtifactRef> PutAsync(Stream content, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken) =>
            Task.FromResult<Stream?>(sha256 == hash ? new MemoryStream(Encoding.UTF8.GetBytes(content)) : null);

        public Task<bool> ExistsAsync(string sha256, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class CapturingRedactor : ISecretRedactor
    {
        public bool WasCalled { get; private set; }

        public string Redact(string text)
        {
            WasCalled = true;
            return text.Replace("leakedsecretvalue12345", "[REDACTED]", StringComparison.Ordinal);
        }

        public string[] RedactLines(string[] lines) => lines.Select(Redact).ToArray();
    }

    private sealed class FakeEmbedding : IEmbeddingProvider
    {
        public List<string> Seen { get; } = [];
        public string Model => "test";
        public int Dimension => EmbeddingOptions.RequiredDimension;

        public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct)
        {
            Seen.AddRange(texts);
            return Task.FromResult<IReadOnlyList<float[]>>(texts.Select(_ => new float[Dimension]).ToList());
        }
    }

    private sealed class FakeSummaries : ISummaryGenerator
    {
        public IReadOnlyList<SummaryDraft> Drafts { get; set; } = [];

        public Task<IReadOnlyList<SummaryDraft>> GenerateAsync(SummaryInput input, CancellationToken ct) =>
            Task.FromResult(Drafts);
    }

    private sealed class FakeInterpretations : IInterpretationStore
    {
        public List<AiInterpretation> Upserted { get; } = [];

        public Task<bool> UpsertAsync(AiInterpretation row, CancellationToken ct)
        {
            Upserted.Add(row);
            return Task.FromResult(true);
        }

        public Task<IReadOnlyList<AiInterpretation>> ListAsync(
            WorkspaceId ws,
            RepositoryId? repo,
            InterpretationSubjectKind? kind,
            bool includeProposed,
            CancellationToken ct) => throw new NotSupportedException();
    }
}

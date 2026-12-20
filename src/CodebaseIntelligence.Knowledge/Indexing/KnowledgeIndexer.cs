using System.Text;
using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Knowledge.Chunking;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Knowledge.Indexing;

internal sealed class KnowledgeIndexer(
    IKnowledgeIndexStore store,
    IEmbeddingProvider embeddingProvider,
    ISecretRedactor redactor,
    ISummaryGenerator summaryGenerator,
    ISummaryDraftValidator summaryValidator,
    IInterpretationStore interpretationStore,
    IArtifactStore artifacts,
    IOptions<ChunkingOptions> chunkingOptions,
    TimeProvider time,
    ILogger<KnowledgeIndexer> logger)
{
    public async Task IndexRepositoryAsync(RepositoryToIndex repo, CancellationToken ct)
    {
        var symbols = await store.GetChunkableSymbolsAsync(repo.RepositoryId, repo.PublishedVersion, ct);
        var files = await store.GetMarkdownFilesAsync(repo.RepositoryId, repo.PublishedVersion, ct);
        var pathToHash = symbols
            .GroupBy(s => s.Path, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().ArtifactSha256, StringComparer.Ordinal);
        var fileLines = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (path, hash) in pathToHash)
        {
            if (hash is null)
            {
                logger.LogWarning("Source content for {Path} was not stored; its symbols are indexed without lines", path);
                fileLines[path] = [];
                continue;
            }

            await using var stream = await artifacts.OpenReadAsync(hash, ct);
            if (stream is null)
            {
                fileLines[path] = [];
                continue;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            var content = await reader.ReadToEndAsync(ct);
            fileLines[path] = redactor.RedactLines(content.Replace("\r\n", "\n").Split('\n'));
        }

        var maxChars = chunkingOptions.Value.MaxChunkChars;
        var chunks = new List<SourceChunk>();
        chunks.AddRange(SymbolChunker.Chunk(
            repo.WorkspaceId,
            repo.RepositoryId,
            repo.PublishedVersion,
            repo.CommitSha,
            symbols,
            path => fileLines.TryGetValue(path, out var lines) ? lines : [],
            maxChars));

        foreach (var file in files)
        {
            if (file.ArtifactSha256 is null)
            {
                logger.LogWarning("Content for markdown file {Path} was not stored; it is not indexed", file.Path);
                continue;
            }

            await using var stream = await artifacts.OpenReadAsync(file.ArtifactSha256, ct);
            if (stream is null)
            {
                continue;
            }

            using var reader = new StreamReader(stream, Encoding.UTF8);
            var content = string.Join('\n', redactor.RedactLines((await reader.ReadToEndAsync(ct)).Split('\n')));
            chunks.AddRange(MarkdownChunker.Chunk(
                repo.WorkspaceId,
                repo.RepositoryId,
                repo.PublishedVersion,
                repo.CommitSha,
                file,
                content,
                maxChars));
        }

        foreach (var chunk in chunks)
        {
            chunk.Text = redactor.Redact(chunk.Text);
            chunk.ContentHash = SymbolChunker.Hash(chunk.Text);
            chunk.TokenEstimate = SymbolChunker.EstimateTokens(chunk.Text);
        }

        await store.UpsertChunksAsync(repo.RepositoryId, repo.PublishedVersion, chunks, ct);

        var needEmbed = await store.FindChunksNeedingEmbeddingAsync(repo.RepositoryId, embeddingProvider.Model, ct);
        if (needEmbed.Count > 0)
        {
            var texts = new List<string>(needEmbed.Count);
            var chunkById = chunks.ToDictionary(c => c.Id);
            foreach (var id in needEmbed)
            {
                if (!chunkById.TryGetValue(id, out var chunk))
                {
                    continue;
                }

                if (chunk.EndLine - chunk.StartLine + 1 < 1)
                {
                    continue;
                }

                texts.Add(chunk.Text);
            }

            if (texts.Count > 0)
            {
                var vectors = await embeddingProvider.EmbedAsync(texts, ct);
                var writes = new List<ChunkEmbeddingWrite>();
                var idx = 0;
                foreach (var id in needEmbed)
                {
                    if (!chunkById.TryGetValue(id, out var chunk))
                    {
                        continue;
                    }

                    if (chunk.EndLine - chunk.StartLine + 1 < 1)
                    {
                        continue;
                    }

                    writes.Add(new ChunkEmbeddingWrite(
                        id,
                        repo.WorkspaceId,
                        repo.RepositoryId,
                        chunk.ContentHash,
                        embeddingProvider.Model,
                        vectors[idx]));
                    idx++;
                }

                await store.UpsertEmbeddingsAsync(writes, embeddingProvider.Dimension, ct);
            }
        }

        var summaryInput = new SummaryInput(
            repo.WorkspaceId,
            repo.RepositoryId,
            repo.PublishedVersion,
            repo.CommitSha,
            symbols,
            files);
        var drafts = await summaryGenerator.GenerateAsync(summaryInput, ct);
        foreach (var draft in drafts)
        {
            var validation = summaryValidator.Validate(draft);
            if (!validation.IsValid)
            {
                logger.LogWarning("Rejected summary draft: {Error}", validation.Error);
                continue;
            }

            var interpretation = new AiInterpretation
            {
                Id = InterpretationId.For(
                    draft.Subject?.ToString() ?? repo.RepositoryId.ToString(),
                    draft.PromptId,
                    draft.PromptVersion,
                    draft.InputHash),
                WorkspaceId = repo.WorkspaceId,
                RepositoryId = repo.RepositoryId,
                SubjectKind = draft.Kind,
                SubjectSymbolId = draft.Subject,
                Origin = Origin.AiInferred,
                Model = draft.Model,
                PromptId = draft.PromptId,
                PromptVersion = draft.PromptVersion,
                InputHash = draft.InputHash,
                Summary = draft.Summary,
                DetailsJson = draft.DetailsJson,
                Evidence = draft.Evidence,
                KnowledgeVersion = repo.PublishedVersion,
                CommitSha = repo.CommitSha,
                Status = InterpretationStatus.Proposed,
                GeneratedAt = time.GetUtcNow(),
            };
            await interpretationStore.UpsertAsync(interpretation, ct);
        }
    }
}

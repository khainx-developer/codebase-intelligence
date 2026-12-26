using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Ingestion;

public sealed class IngestionPipeline(
    IIngestionStore store,
    IGitConnector git,
    IArtifactStore artifacts,
    IServiceProvider services,
    IOptions<IngestionOptions> options,
    TimeProvider time,
    ILogger<IngestionPipeline> logger)
{
    public async Task RunAsync(ClaimedJob job, CancellationToken ct)
    {
        BuildingVersion? version = null;
        try
        {
            await store.SetPhaseAsync(job, IngestionPhase.Fetching, ct);
            await git.EnsureMirrorAsync(job.RepositoryId, job.Location, ct);
            var latest = job.TargetCommitSha.Length == 0;
            var resolved = await git.ResolveCommitAsync(
                job.RepositoryId,
                latest ? job.DefaultBranch : job.TargetCommitSha,
                ct);
            if (IsFullObjectId(job.TargetCommitSha)
                && !string.Equals(resolved, job.TargetCommitSha, StringComparison.OrdinalIgnoreCase))
            {
                throw new IngestionPermanentException(
                    $"Target commit {job.TargetCommitSha} does not match resolved commit {resolved}.");
            }

            job = job with { TargetCommitSha = resolved };
            if (latest)
            {
                await store.SetTargetCommitAsync(job, resolved, ct);
            }

            if (string.Equals(resolved, job.LastIndexedCommit, StringComparison.OrdinalIgnoreCase)
                && !await store.NeedsAnalysisAsync(job, ct))
            {
                await store.CompleteNoOpAsync(job, ct);
                return;
            }

            version = await store.BeginVersionAsync(job, ct);
            job = job with { KnowledgeVersionId = version.Id, Checkpoint = job.Checkpoint };

            await store.SetPhaseAsync(job, IngestionPhase.Enumerating, ct);
            var listing = await git.ListFilesAsync(job.RepositoryId, resolved, ct);
            var presentPaths = listing.Included.Select(e => e.Path).ToHashSet(StringComparer.Ordinal);

            await store.SetPhaseAsync(job, IngestionPhase.Upserting, ct);
            await using var checkout = await git.CheckoutAsync(job.RepositoryId, resolved, ct);
            var batch = new List<GitTreeEntry>(options.Value.BatchSize);
            foreach (var entry in listing.Included)
            {
                if (job.Checkpoint is not null
                    && string.CompareOrdinal(entry.Path, job.Checkpoint) <= 0)
                {
                    continue;
                }

                batch.Add(await StoreContentAsync(checkout.RootPath, entry, ct));
                if (batch.Count >= options.Value.BatchSize)
                {
                    await store.UpsertBatchAsync(job, version, batch, ct);
                    job = job with { Checkpoint = batch[^1].Path };
                    batch.Clear();
                }
            }

            if (batch.Count > 0)
            {
                await store.UpsertBatchAsync(job, version, batch, ct);
                job = job with { Checkpoint = batch[^1].Path };
            }

            await store.SetPhaseAsync(job, IngestionPhase.Closing, ct);
            await store.CloseMissingAsync(job, version, presentPaths, ct);

            await store.SetPhaseAsync(job, IngestionPhase.Analyzing, ct);
            var extraction = await AnalyzeAsync(job, resolved, listing, ct);

            await store.SetPhaseAsync(job, IngestionPhase.Publishing, ct);
            await store.PublishAsync(job, version, extraction, ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (IngestionPermanentException ex)
        {
            logger.LogError(ex, "Permanent ingestion failure for job {JobId}", job.JobId);
            await store.FailAsync(job, version, ex.Message, ct);
        }
        catch (Exception ex)
        {
            if (job.Attempts < options.Value.MaxAttempts)
            {
                var next = time.GetUtcNow()
                    + RetryBackoff.DelayFor(
                        job.Attempts,
                        options.Value.RetryBaseDelay,
                        options.Value.RetryMaxDelay);
                logger.LogWarning(
                    ex,
                    "Transient ingestion failure for job {JobId}; requeue until {NextAttemptAt}",
                    job.JobId,
                    next);
                await store.RequeueAsync(job, ex.Message, next, ct);
            }
            else
            {
                logger.LogError(ex, "Ingestion job {JobId} failed after max attempts", job.JobId);
                await store.FailAsync(job, version, ex.Message, ct);
            }
        }
    }

    // Raw content goes to the artifact store so knowledge indexing can read it by SHA-256 (ADR 0032).
    private async Task<GitTreeEntry> StoreContentAsync(string rootPath, GitTreeEntry entry, CancellationToken ct)
    {
        var root = Path.GetFullPath(rootPath);
        var full = Path.GetFullPath(Path.Combine(root, entry.Path));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || !File.Exists(full))
        {
            logger.LogWarning("File {Path} is not present in the commit checkout; its content was not stored", entry.Path);
            return entry;
        }

        await using var stream = File.OpenRead(full);
        var artifact = await artifacts.PutAsync(stream, ct);
        return entry with { ArtifactSha256 = artifact.Sha256 };
    }

    private async Task<CodeExtractionResult> AnalyzeAsync(
        ClaimedJob job,
        string commitSha,
        GitTreeListing listing,
        CancellationToken ct)
    {
        var languages = listing.Included
            .Select(e => LanguageDetector.FromPath(e.Path))
            .Where(l => l is SourceLanguage.CSharp or SourceLanguage.TypeScript)
            .Distinct()
            .OrderBy(l => l)
            .ToList();

        if (languages.Count == 0)
        {
            return new CodeExtractionResult([], [], []);
        }

        await using var checkout = await git.CheckoutAsync(job.RepositoryId, commitSha, ct);
        var request = new CodeAnalysisRequest(job.RepositoryId, checkout.RootPath, commitSha);

        var symbols = new List<ExtractedSymbol>();
        var relationships = new List<ExtractedRelationship>();
        var diagnostics = new List<AnalysisDiagnostic>();

        foreach (var language in languages)
        {
            var analyzer = services.GetKeyedService<ICodeAnalyzer>(language);
            if (analyzer is null)
            {
                continue;
            }

            var result = await analyzer.AnalyzeAsync(request, ct);
            symbols.AddRange(result.Symbols);
            relationships.AddRange(result.Relationships);
            diagnostics.AddRange(result.Diagnostics);
        }

        symbols.Sort(static (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        relationships.Sort(static (a, b) => a.Id.Value.CompareTo(b.Id.Value));
        diagnostics.Sort(static (a, b) => string.CompareOrdinal(a.Code, b.Code));

        return new CodeExtractionResult(symbols, relationships, diagnostics);
    }

    private static bool IsFullObjectId(string value) =>
        value.Length is 40 or 64
        && value.All(static c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');
}

using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Application.Linking;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.Documents;

internal sealed record DocumentIngestionResult(int Documents, int Sections, int SkippedFiles);

internal sealed class DocumentIngestionService(
    MarkdownFileScanner scanner,
    IDocumentStore store,
    IExplicitLinkService linker,
    IOptions<DocumentOptions> options,
    ILogger<DocumentIngestionService> logger)
{
    public async Task<DocumentIngestionResult> IngestAsync(WorkspaceId workspace, CancellationToken ct)
    {
        var settings = options.Value;
        var repository = new RepositoryId(Guid.Parse(settings.RepositoryId));

        var scan = scanner.Scan(settings);

        // A skipped file is still "seen" so the store does not mistake it for a deletion.
        var seenPaths = new HashSet<string>(StringComparer.Ordinal);
        var snapshots = new List<DocumentSnapshot>(scan.Files.Count);

        // Line numbers in link evidence refer to this exact text, so it is kept until the links are written.
        var linkInputs = new List<DocumentLinkInput>(scan.Files.Count);
        var skipped = 0;
        long totalBytes = 0;

        foreach (var path in scan.SkippedOversizePaths)
        {
            seenPaths.Add(path);
            skipped++;
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning("Skipping {SourcePath}: larger than {MaxFileBytes} bytes", path, settings.MaxFileBytes);
            }
        }

        foreach (var file in scan.Files)
        {
            // Everything is read before the store is called, so a read failure or cancellation stores nothing.
            var bytes = await File.ReadAllBytesAsync(file.FullPath, ct);

            // The file may have grown between the scan and the read.
            if (bytes.LongLength > settings.MaxFileBytes)
            {
                throw new DocumentIngestionException(
                    $"A Markdown file grew beyond {settings.MaxFileBytes} bytes while the run was reading it; run again.");
            }

            totalBytes += bytes.LongLength;
            if (totalBytes > settings.MaxTotalBytes)
            {
                throw new DocumentIngestionException(
                    $"The Markdown files read exceed {settings.MaxTotalBytes} bytes in total; raise Documents:MaxTotalBytes or narrow Documents:Paths.");
            }

            seenPaths.Add(file.SourcePath);

            if (!DocumentHasher.TryNormalize(bytes, out var text))
            {
                skipped++;
                if (logger.IsEnabled(LogLevel.Warning))
                {
                    logger.LogWarning("Skipping {SourcePath}: not valid UTF-8", file.SourcePath);
                }

                continue;
            }

            var hash = DocumentHasher.Hash(text);
            snapshots.Add(new DocumentSnapshot(file.SourcePath, hash, MarkdownSectionSplitter.Split(text)));
            linkInputs.Add(new DocumentLinkInput(file.SourcePath, text, hash));
        }

        await store.SaveRunAsync(workspace, repository, snapshots, seenPaths, foundAnyFile: snapshots.Count > 0, ct);

        // Linking runs in its own transaction after the documents are committed. It is idempotent, so a failure
        // propagates and the next run repeats it.
        if (linkInputs.Count > 0)
        {
            var links = await linker.LinkDocumentsAsync(workspace, repository, linkInputs, ct);
            LogLinks(links);
        }

        var sections = snapshots.Sum(s => s.Sections.Count);
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Ingested {DocumentCount} Markdown documents with {SectionCount} sections, skipped {SkippedCount} files",
                snapshots.Count,
                sections,
                skipped);
        }

        return new DocumentIngestionResult(snapshots.Count, sections, skipped);
    }

    private void LogLinks(LinkResult links)
    {
        foreach (var warning in links.Warnings)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning("Document linking: {Warning}", warning);
            }
        }

        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Linked documents: {Stored} links stored, {UnresolvedJiraTargets} unresolved Jira targets, {UnknownProjectKeys} unknown project prefixes, {UnresolvedPaths} unresolved paths",
                links.Stored,
                links.UnresolvedJiraTargets,
                links.UnknownProjectKeys,
                links.UnresolvedPaths);
        }
    }
}

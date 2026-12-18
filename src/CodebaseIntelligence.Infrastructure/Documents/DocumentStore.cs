using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using CodebaseIntelligence.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Documents;

internal sealed class DocumentStore(AppDbContext db) : IDocumentStore
{
    public async Task SaveRunAsync(
        WorkspaceId workspace,
        RepositoryId repository,
        IReadOnlyList<DocumentSnapshot> documents,
        IReadOnlySet<string> seenPaths,
        bool foundAnyFile,
        CancellationToken ct)
    {
        var snapshots = new Dictionary<string, DocumentSnapshot>(StringComparer.Ordinal);
        foreach (var snapshot in documents)
        {
            var path = DeterministicId.NormalizePath(snapshot.SourcePath);
            if (!snapshots.TryAdd(path, snapshot))
            {
                throw new ArgumentException($"Duplicate document path '{path}' in one run.", nameof(documents));
            }
        }

        var seen = new HashSet<string>(seenPaths.Select(DeterministicId.NormalizePath), StringComparer.Ordinal);
        seen.UnionWith(snapshots.Keys);

        db.ChangeTracker.Clear();
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        // The FK alone would accept another workspace's repository, so check ownership explicitly.
        var ownsRepository = await db.Repositories
            .AnyAsync(r => r.Id == repository && r.WorkspaceId == workspace, ct);
        if (!ownsRepository)
        {
            throw new InvalidOperationException("The repository does not belong to the workspace.");
        }

        var existing = await db.Documents
            .Where(d => d.WorkspaceId == workspace && d.RepositoryId == repository)
            .ToDictionaryAsync(d => d.SourcePath, StringComparer.Ordinal, ct);

        // A run that found nothing usually means a wrong root or path, not that every document was deleted.
        var activeCount = existing.Values.Count(d => d.IsActive);
        if (!foundAnyFile && activeCount > 0)
        {
            throw new DocumentIngestionException(
                "no markdown documents were found under the configured paths, but " + activeCount
                + " active documents exist for this repository; nothing was changed");
        }

        foreach (var (path, snapshot) in snapshots)
        {
            if (!existing.TryGetValue(path, out var document))
            {
                document = new Document
                {
                    Id = DocumentId.For(workspace, repository, path),
                    WorkspaceId = workspace,
                    RepositoryId = repository,
                    SourcePath = path,
                    ContentHash = snapshot.ContentHash,
                    Version = 1,
                };
                db.Documents.Add(document);
                AddSections(document, snapshot);
            }
            else if (document.ContentHash == snapshot.ContentHash)
            {
                document.IsActive = true;
            }
            else
            {
                document.ContentHash = snapshot.ContentHash;
                document.Version++;
                document.IsActive = true;

                // The one deliberate exception to "never delete Section rows": SectionId is derived from the ordinal,
                // so a changed document's sections shift and are replaced wholesale in this transaction.
                // Document rows are never deleted, and sections of unchanged or inactive documents are never touched.
                var documentId = document.Id;
                await db.Sections
                    .Where(s => s.WorkspaceId == workspace && s.DocumentId == documentId)
                    .ExecuteDeleteAsync(ct);
                AddSections(document, snapshot);
            }
        }

        foreach (var document in existing.Values)
        {
            if (document.IsActive && !seen.Contains(document.SourcePath))
            {
                document.IsActive = false;
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        db.ChangeTracker.Clear();
    }

    private void AddSections(Document document, DocumentSnapshot snapshot)
    {
        foreach (var section in snapshot.Sections)
        {
            db.Sections.Add(new Section
            {
                Id = SectionId.For(document.Id, section.Ordinal),
                WorkspaceId = document.WorkspaceId,
                DocumentId = document.Id,
                RepositoryId = document.RepositoryId,
                SourcePath = document.SourcePath,
                ContentHash = document.ContentHash,
                Version = document.Version,
                Ordinal = section.Ordinal,
                ParentOrdinal = section.ParentOrdinal,
                Level = section.Level,
                Title = section.Title,
                Text = section.Text,
                StartLine = section.StartLine,
                EndLine = section.EndLine,
            });
        }
    }
}

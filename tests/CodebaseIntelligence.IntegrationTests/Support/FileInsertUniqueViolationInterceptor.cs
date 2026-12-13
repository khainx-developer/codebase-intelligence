using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;

namespace CodebaseIntelligence.IntegrationTests.Support;

/// <summary>Forces a Postgres unique-violation on the first file insert in a save batch.</summary>
internal sealed class FileInsertUniqueViolationInterceptor : SaveChangesInterceptor
{
    private int _triggered;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (_triggered == 0
            && eventData.Context?.ChangeTracker.Entries<SourceFile>().Any(e => e.State == EntityState.Added) == true)
        {
            _triggered++;
            throw new DbUpdateException(
                "duplicate key value violates unique constraint \"UX_files_RepositoryId_Path_current\"",
                new PostgresException(
                    "duplicate key",
                    "ERROR",
                    "ERROR",
                    "23505",
                    constraintName: "UX_files_RepositoryId_Path_current"));
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }
}

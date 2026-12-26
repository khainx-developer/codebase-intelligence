using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CodebaseIntelligence.IntegrationTests.Git;

/// <summary>Fails the checkpoint compare-and-set, which runs after the commit rows are written in the same transaction.</summary>
internal sealed class CheckpointUpdateFaultInterceptor : DbCommandInterceptor
{
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("UPDATE git_change_checkpoints", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("simulated failure moving the checkpoint");
        }

        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }
}

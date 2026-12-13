using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CodebaseIntelligence.IntegrationTests.Support;

internal sealed class RepositoryUpdateFaultInterceptor : DbCommandInterceptor
{
    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("repositories", StringComparison.OrdinalIgnoreCase)
            && command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
            && command.CommandText.Contains("LastIndexedCommit", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("simulated failure updating repository during publish");
        }

        return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }
}

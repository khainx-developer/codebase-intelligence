using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Application.Abstractions.Audit;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace CodebaseIntelligence.Mcp;

internal static class AuditCallToolFilter
{
    private static readonly TimeSpan AuditWriteTimeout = TimeSpan.FromSeconds(5);

    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Apply(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (request, cancellationToken) =>
        {
            var services = request.Services ?? throw new InvalidOperationException("Missing request services.");
            var time = services.GetRequiredService<TimeProvider>();
            var recorder = services.GetRequiredService<ToolOutcomeRecorder>();
            var caller = services.GetRequiredService<ICallerContext>();
            var auditLog = services.GetRequiredService<IAuditLog>();
            var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("CodebaseIntelligence.Mcp.Audit");

            var start = time.GetTimestamp();
            CallToolResult result;
            try
            {
                result = await next(request, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                recorder.Record(ToolCallOutcome.Error);
                result = ToolResultMapper.UnexpectedError(recorder);
            }

            var identity = caller.Current;
            if (identity?.Kind == ApiKeyKind.Workspace
                && identity.WorkspaceId is { } workspaceId
                && identity.KeyId is { } keyId)
            {
                var outcome = recorder.Outcome ?? (result.IsError == true ? ToolCallOutcome.Invalid : ToolCallOutcome.Ok);
                var args = AuditArgumentRedactor.Redact(request.Params.Arguments);
                var durationMs = (int)time.GetElapsedTime(start).TotalMilliseconds;
                var entry = new ToolCallAuditEntry(
                    workspaceId,
                    keyId,
                    request.Params.Name,
                    outcome,
                    args,
                    durationMs,
                    time.GetUtcNow());

                try
                {
                    using var auditCts = new CancellationTokenSource(AuditWriteTimeout);
                    await auditLog.WriteAsync(entry, auditCts.Token);
                }
                catch (Exception ex)
                {
                    logger.LogError(
                        ex,
                        "Audit write failed for tool {ToolName} ({ExceptionType}).",
                        request.Params.Name,
                        ex.GetType().Name);
                }
            }

            return result;
        };
}

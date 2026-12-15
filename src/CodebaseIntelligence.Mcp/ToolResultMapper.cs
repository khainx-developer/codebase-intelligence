using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.Mcp;

internal static class ToolResultMapper
{
    public const string NotFoundMessage = "Not found.";
    private const string UnexpectedErrorMessage = "An unexpected error occurred.";

    public static CallToolResult Map<T>(ServiceResult<T> result, ToolOutcomeRecorder recorder)
    {
        return result.Outcome switch
        {
            ServiceOutcome.Ok or ServiceOutcome.Created => Ok(result.Value, recorder),
            ServiceOutcome.NotFound => Error(NotFoundMessage, ToolCallOutcome.NotFound, recorder),
            ServiceOutcome.Invalid => Error(result.Error ?? "Invalid request.", ToolCallOutcome.Invalid, recorder),
            _ => Unexpected(recorder),
        };
    }

    public static CallToolResult Invalid(string message, ToolOutcomeRecorder recorder) =>
        Error(message, ToolCallOutcome.Invalid, recorder);

    public static CallToolResult UnexpectedError(ToolOutcomeRecorder recorder) => Unexpected(recorder);

    private static CallToolResult Ok<T>(T? value, ToolOutcomeRecorder recorder)
    {
        recorder.Record(ToolCallOutcome.Ok);
        var json = JsonSerializer.Serialize(value, McpJsonOptions.Serializer);
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = json }],
        };
    }

    private static CallToolResult Error(string message, ToolCallOutcome outcome, ToolOutcomeRecorder recorder)
    {
        recorder.Record(outcome);
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = message }],
            IsError = true,
        };
    }

    private static CallToolResult Unexpected(ToolOutcomeRecorder recorder)
    {
        recorder.Record(ToolCallOutcome.Error);
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = UnexpectedErrorMessage }],
            IsError = true,
        };
    }
}

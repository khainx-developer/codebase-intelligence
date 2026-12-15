using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Mcp;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.UnitTests.Mcp;

public sealed class ToolResultMapperTests
{
    [Fact]
    public void Ok_page_serializes_warnings_cursor_and_evidence_fields()
    {
        var recorder = new ToolOutcomeRecorder();
        var evidence = new EvidenceDto(
            new RepositoryId(Guid.Parse("11111111-1111-1111-1111-111111111111")),
            null,
            "src/Foo.cs",
            new string('a', 40),
            1,
            10);
        var item = new SymbolDto(
            new SymbolId(Guid.Parse("22222222-2222-2222-2222-222222222222")),
            "Foo",
            "Ns.Foo",
            SymbolKind.Class,
            SourceLanguage.CSharp,
            evidence.RepositoryId,
            evidence);
        var page = new Page<SymbolDto>([item], "cursor-1", true, [PageLimitHelper.MaxLimitWarning]);
        var result = ToolResultMapper.Map(new ServiceResult<Page<SymbolDto>>(ServiceOutcome.Ok, page, null), recorder);

        Assert.NotEqual(true, result.IsError);
        Assert.Equal(ToolCallOutcome.Ok, recorder.Outcome);
        var json = GetText(result);
        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.GetProperty("truncated").GetBoolean());
        Assert.Equal("cursor-1", doc.RootElement.GetProperty("nextCursor").GetString());
        Assert.Contains(PageLimitHelper.MaxLimitWarning, doc.RootElement.GetProperty("warnings")[0].GetString());
        var first = doc.RootElement.GetProperty("items")[0];
        Assert.Equal("11111111-1111-1111-1111-111111111111", first.GetProperty("repositoryId").GetString());
        Assert.Equal("22222222-2222-2222-2222-222222222222", first.GetProperty("id").GetString());
        Assert.Equal("src/Foo.cs", first.GetProperty("evidence").GetProperty("path").GetString());
        Assert.Equal(1, first.GetProperty("evidence").GetProperty("startLine").GetInt32());
    }

    [Fact]
    public void NotFound_uses_constant_message()
    {
        var recorder = new ToolOutcomeRecorder();
        var a = ToolResultMapper.Map(new ServiceResult<object>(ServiceOutcome.NotFound, null, null), recorder);
        var b = ToolResultMapper.Map(new ServiceResult<object>(ServiceOutcome.NotFound, null, null), new ToolOutcomeRecorder());
        Assert.Equal(ToolResultMapper.NotFoundMessage, GetText(a));
        Assert.Equal(GetText(a), GetText(b));
        Assert.True(a.IsError);
        Assert.Equal(ToolCallOutcome.NotFound, recorder.Outcome);
    }

    [Fact]
    public void Invalid_propagates_message()
    {
        var recorder = new ToolOutcomeRecorder();
        var result = ToolResultMapper.Map(
            new ServiceResult<object>(ServiceOutcome.Invalid, null, "depth must be between 1 and 3."),
            recorder);
        Assert.Equal("depth must be between 1 and 3.", GetText(result));
        Assert.Equal(ToolCallOutcome.Invalid, recorder.Outcome);
    }

    [Fact]
    public void Unexpected_failure_hides_exception_details()
    {
        var recorder = new ToolOutcomeRecorder();
        var result = ToolResultMapper.Map(new ServiceResult<object>(ServiceOutcome.Conflict, null, "db"), recorder);
        var text = GetText(result);
        Assert.True(result.IsError);
        Assert.DoesNotContain("db", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Conflict", text, StringComparison.Ordinal);
        Assert.Equal(ToolCallOutcome.Error, recorder.Outcome);
    }

    private static string GetText(CallToolResult result) =>
        string.Concat(result.Content?.OfType<TextContentBlock>().Select(c => c.Text) ?? []);
}

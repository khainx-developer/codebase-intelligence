using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Audit;

namespace CodebaseIntelligence.UnitTests.Mcp;

public sealed partial class AuditArgumentRedactorTests
{
    private static string KeyPayload => "ci_abcd1234_" + new string('A', 43);

    [Fact]
    public void Redacts_api_key_in_query()
    {
        var args = new Dictionary<string, JsonElement>
        {
            ["query"] = JsonSerializer.SerializeToElement($"{KeyPayload} foo"),
        };
        var json = AuditArgumentRedactor.Redact(args);
        Assert.Contains("[REDACTED]", json, StringComparison.Ordinal);
        Assert.DoesNotMatch(AuditArgumentRedactorTestsRegex(), json);
    }

    [Fact]
    public void Redacts_two_keys_in_one_value()
    {
        var args = new Dictionary<string, JsonElement>
        {
            ["query"] = JsonSerializer.SerializeToElement($"{KeyPayload} and {KeyPayload}"),
        };
        var json = AuditArgumentRedactor.Redact(args);
        Assert.Equal(2, json.Split("[REDACTED]", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public void Redacts_key_in_cursor()
    {
        var args = new Dictionary<string, JsonElement>
        {
            ["cursor"] = JsonSerializer.SerializeToElement(KeyPayload),
        };
        var json = AuditArgumentRedactor.Redact(args);
        Assert.Contains("[REDACTED]", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Drops_non_allowlisted_arguments()
    {
        var args = new Dictionary<string, JsonElement>
        {
            ["query"] = JsonSerializer.SerializeToElement("x"),
            ["workspaceId"] = JsonSerializer.SerializeToElement(Guid.NewGuid()),
            ["authorization"] = JsonSerializer.SerializeToElement("secret"),
        };
        var json = AuditArgumentRedactor.Redact(args);
        Assert.Contains("query", json, StringComparison.Ordinal);
        Assert.DoesNotContain("workspaceId", json, StringComparison.Ordinal);
        Assert.DoesNotContain("authorization", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Truncates_long_query_to_max_length_with_marker()
    {
        var args = new Dictionary<string, JsonElement>
        {
            ["query"] = JsonSerializer.SerializeToElement(new string('q', 10_000)),
        };
        var json = AuditArgumentRedactor.Redact(args);
        Assert.True(json.Length <= AuditArgumentRedactor.MaxLength);
        Assert.EndsWith(AuditArgumentRedactor.TruncationMarker, json, StringComparison.Ordinal);
    }

    [Fact]
    public void Null_or_empty_arguments_return_empty_object()
    {
        Assert.Equal("{}", AuditArgumentRedactor.Redact(null));
        Assert.Equal("{}", AuditArgumentRedactor.Redact(new Dictionary<string, JsonElement>()));
    }

    [Fact]
    public void Allowlists_architecture_tool_arguments()
    {
        var args = new Dictionary<string, JsonElement>
        {
            ["question"] = JsonSerializer.SerializeToElement("what runs billing?"),
            ["tokenBudget"] = JsonSerializer.SerializeToElement(3000),
            ["includeProposed"] = JsonSerializer.SerializeToElement(true),
            ["internalTraceId"] = JsonSerializer.SerializeToElement("drop-me"),
        };
        var json = AuditArgumentRedactor.Redact(args);
        Assert.Contains("question", json, StringComparison.Ordinal);
        Assert.Contains("tokenBudget", json, StringComparison.Ordinal);
        Assert.Contains("includeProposed", json, StringComparison.Ordinal);
        Assert.DoesNotContain("internalTraceId", json, StringComparison.Ordinal);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"ci_[a-z0-9]{8}_[A-Za-z0-9_-]{43}")]
    private static partial System.Text.RegularExpressions.Regex AuditArgumentRedactorTestsRegex();
}

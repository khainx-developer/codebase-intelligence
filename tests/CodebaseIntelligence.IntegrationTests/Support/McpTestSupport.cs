using System.Net.Http.Headers;
using System.Text.Json;
using CodebaseIntelligence.Mcp;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.IntegrationTests.Support;

internal static class McpTestSupport
{
    public static async Task<McpClient> ConnectAsync(WebApplicationFactory<Program> factory, string bearerKey, CancellationToken ct)
    {
        var handler = factory.Server.CreateHandler();
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://localhost") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", bearerKey);
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri("https://localhost/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
            },
            http,
            NullLoggerFactory.Instance);
        return await McpClient.CreateAsync(transport, null, NullLoggerFactory.Instance, ct);
    }

    public static string ToolText(CallToolResult result) =>
        string.Concat(result.Content?.OfType<TextContentBlock>().Select(c => c.Text) ?? []);

    public static JsonElement ParseToolJson(CallToolResult result) =>
        JsonDocument.Parse(ToolText(result)).RootElement;

    public static JsonSerializerOptions JsonOptions => McpJsonOptions.Serializer;

    public static string SchemaPropertyType(JsonElement propertySchema) =>
        propertySchema.GetProperty("type") switch
        {
            { ValueKind: JsonValueKind.String } t => t.GetString()!,
            { ValueKind: JsonValueKind.Array } t => t.EnumerateArray()
                .Select(e => e.GetString())
                .First(s => !string.Equals(s, "null", StringComparison.Ordinal))!,
            _ => throw new InvalidOperationException("Unexpected JSON schema type."),
        };
}

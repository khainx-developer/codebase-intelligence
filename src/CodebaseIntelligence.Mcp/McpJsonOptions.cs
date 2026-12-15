using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Mcp;

internal static class McpJsonOptions
{
    private static readonly JsonSerializerOptions SerializerInstance = Create();

    public static JsonSerializerOptions Serializer => SerializerInstance;

    public static JsonSerializerOptions Create() =>
        new(JsonSerializerDefaults.Web)
        {
            TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
            Converters =
            {
                new JsonStringEnumConverter(),
                new StrongIdJsonConverter<RepositoryId>(v => v.Value, g => new RepositoryId(g)),
                new StrongIdJsonConverter<SymbolId>(v => v.Value, g => new SymbolId(g)),
                new StrongIdJsonConverter<FileId>(v => v.Value, g => new FileId(g)),
                new StrongIdJsonConverter<RelationshipId>(v => v.Value, g => new RelationshipId(g)),
            },
        };

    private sealed class StrongIdJsonConverter<T>(Func<T, Guid> get, Func<Guid, T> create) : JsonConverter<T>
    {
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            Guid.TryParse(reader.GetString(), out var guid)
                ? create(guid)
                : throw new JsonException("Expected a GUID string.");

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            writer.WriteStringValue(get(value));
    }
}

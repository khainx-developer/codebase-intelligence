using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Infrastructure.Ingestion;

internal static class SourceLanguageResolver
{
    public static SourceLanguage FromPath(string path)
    {
        var ext = Path.GetExtension(path);
        return ext.ToLowerInvariant() switch
        {
            ".cs" => SourceLanguage.CSharp,
            ".ts" => SourceLanguage.TypeScript,
            ".tsx" => SourceLanguage.TypeScript,
            ".js" => SourceLanguage.JavaScript,
            ".jsx" => SourceLanguage.JavaScript,
            ".md" => SourceLanguage.Markdown,
            ".json" => SourceLanguage.Json,
            ".xml" => SourceLanguage.Xml,
            ".yaml" or ".yml" => SourceLanguage.Yaml,
            _ => SourceLanguage.Unknown,
        };
    }
}

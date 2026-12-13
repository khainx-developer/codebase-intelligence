using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Ingestion;

namespace CodebaseIntelligence.UnitTests;

public sealed class LanguageDetectorTests
{
    [Theory]
    [InlineData("a.cs", SourceLanguage.CSharp)]
    [InlineData("a.ts", SourceLanguage.TypeScript)]
    [InlineData("a.md", SourceLanguage.Markdown)]
    [InlineData("a.unknown", SourceLanguage.Unknown)]
    public void Maps_extension_to_language(string path, SourceLanguage expected) =>
        Assert.Equal(expected, LanguageDetector.FromPath(path));
}

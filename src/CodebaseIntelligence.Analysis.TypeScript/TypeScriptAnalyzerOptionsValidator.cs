using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Analysis.TypeScript;

internal sealed class TypeScriptAnalyzerOptionsValidator : IValidateOptions<TypeScriptAnalyzerOptions>
{
    public ValidateOptionsResult Validate(string? name, TypeScriptAnalyzerOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.NodePath))
        {
            return ValidateOptionsResult.Fail("NodePath must be non-empty.");
        }

        if (options.Timeout <= TimeSpan.Zero)
        {
            return ValidateOptionsResult.Fail("Timeout must be positive.");
        }

        if (options.MaxOutputBytes <= 0)
        {
            return ValidateOptionsResult.Fail("MaxOutputBytes must be positive.");
        }

        var scriptPath = ResolveScriptPath(options);
        if (string.IsNullOrWhiteSpace(scriptPath) || !File.Exists(scriptPath))
        {
            return ValidateOptionsResult.Fail($"TypeScript analyzer script was not found at '{scriptPath}'.");
        }

        return ValidateOptionsResult.Success;
    }

    internal static string ResolveScriptPath(TypeScriptAnalyzerOptions options) =>
        !string.IsNullOrWhiteSpace(options.ToolScriptPath)
            ? Path.GetFullPath(options.ToolScriptPath)
            : Path.Combine(Path.GetFullPath(options.ToolDirectory), "src", "cli.js");
}

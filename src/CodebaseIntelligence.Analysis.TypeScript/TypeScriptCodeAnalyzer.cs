using System.Text.Json;
using CodebaseIntelligence.Analysis.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Analysis.TypeScript;

public sealed class TypeScriptCodeAnalyzer : ICodeAnalyzer
{
    public const string AnalyzerVersion = "1.0.0";

    private readonly NodeProcessRunner _runner;
    private readonly IOptions<TypeScriptAnalyzerOptions> _options;
    private readonly ILogger<TypeScriptCodeAnalyzer> _logger;

    internal TypeScriptCodeAnalyzer(
        NodeProcessRunner runner,
        IOptions<TypeScriptAnalyzerOptions> options,
        ILogger<TypeScriptCodeAnalyzer> logger)
    {
        _runner = runner;
        _options = options;
        _logger = logger;
    }

    public async Task<CodeExtractionResult> AnalyzeAsync(CodeAnalysisRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var rootPath = Path.GetFullPath(request.RootPath);
        if (!Directory.Exists(rootPath))
        {
            throw new DirectoryNotFoundException($"Repository root '{rootPath}' does not exist.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var run = await _runner.RunAsync(rootPath, cancellationToken).ConfigureAwait(false);
        if (run.Outcome != NodeRunOutcome.Completed)
        {
            _logger.LogWarning(
                "TypeScript analyzer process failed with outcome {Outcome} (exit {ExitCode})",
                run.Outcome,
                run.ExitCode);
            return ProcessFailureDiagnostics.ForOutcome(run.Outcome, run, _options.Value);
        }

        try
        {
            var document = JsonSerializer.Deserialize<ExtractionDocumentDto>(run.Stdout!, ExtractionDocumentDto.SerializerOptions)
                ?? throw new ExtractionValidationException("Analyzer output was empty.");
            return ExtractionMapper.Map(document, request);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "TypeScript analyzer returned invalid JSON");
            return ProcessFailureDiagnostics.InvalidOutput(ex.Message);
        }
        catch (ExtractionValidationException ex)
        {
            _logger.LogWarning(ex, "TypeScript analyzer JSON failed validation");
            return ProcessFailureDiagnostics.InvalidOutput(ex.Message);
        }
    }
}

using System.Collections.Concurrent;
using CodebaseIntelligence.Analysis.Abstractions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.MSBuild;
using Microsoft.Extensions.Logging;

namespace CodebaseIntelligence.Analysis.DotNet;

/// <summary>
/// Extracts projects, packages, declarations and relationships from a C# source tree. Each project is loaded and
/// analyzed inside its own failure boundary: a project that cannot load becomes a diagnostic and the rest continue.
/// </summary>
public sealed class DotNetCodeAnalyzer(ILogger<DotNetCodeAnalyzer> logger, TimeProvider timeProvider) : ICodeAnalyzer
{
    /// <summary>Stamped on every extracted item. Bump it when the extraction rules change so stored facts can be recognized as stale.</summary>
    public const string AnalyzerVersion = "1.0.0";

    public async Task<CodeExtractionResult> AnalyzeAsync(CodeAnalysisRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var rootPath = Path.GetFullPath(request.RootPath);
        if (!Directory.Exists(rootPath))
        {
            throw new DirectoryNotFoundException($"Repository root '{rootPath}' does not exist.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        var started = timeProvider.GetTimestamp();
        var builder = new ExtractionBuilder(request.RepositoryId, request.CommitSha);
        var projects = ProjectDiscovery.FindProjects(rootPath);
        var projectKeys = projects.ToDictionary(p => p.RelativePath, p => ExtractionKeys.Project(p.RelativePath), StringComparer.Ordinal);
        var projectPathIndex = projects.ToDictionary(
            p => p.RelativePath.Replace('\\', '/'),
            p => p.RelativePath,
            StringComparer.OrdinalIgnoreCase);

        foreach (var project in projects)
        {
            ProjectFileRecorder.Record(builder, rootPath, project, projectKeys);
        }

        MSBuildRegistration.EnsureRegistered();
        var workspaceProblems = new ConcurrentQueue<AnalysisDiagnostic>();
        using var workspace = MSBuildWorkspace.Create();
        using var _ = workspace.RegisterWorkspaceFailedHandler(args => workspaceProblems.Enqueue(new AnalysisDiagnostic(
            WorkspaceDiagnosticSeverity.For(args.Diagnostic.Kind == WorkspaceDiagnosticKind.Failure, args.Diagnostic.Message),
            "workspace-diagnostic",
            args.Diagnostic.Message,
            WorkspaceDiagnosticPath(args.Diagnostic.Message, projectPathIndex),
            null)));

        var extractor = new DeclarationExtractor(builder, rootPath);
        foreach (var project in projects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var loaded = await OpenProjectAsync(workspace, project, builder, logger, cancellationToken);
            if (loaded is null)
            {
                continue;
            }

            try
            {
                await extractor.CollectAsync(loaded, project.RelativePath, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Analysis of project {ProjectPath} failed; continuing with the remaining projects", project.RelativePath);
                builder.AddDiagnostic(new AnalysisDiagnostic(AnalysisSeverity.Error, "project-analysis-failed", ex.Message, project.RelativePath, null));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        extractor.EmitRelationships(cancellationToken);
        foreach (var problem in workspaceProblems)
        {
            builder.AddDiagnostic(problem);
        }

        var result = builder.Build();
        var elapsedMs = timeProvider.GetElapsedTime(started).TotalMilliseconds;
        var projectCount = projects.Count;
        var symbolCount = result.Symbols.Count;
        var relationshipCount = result.Relationships.Count;
        var diagnosticCount = result.Diagnostics.Count;
        var commitSha = request.CommitSha;
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Analyzed {ProjectCount} C# projects at {CommitSha}: {SymbolCount} symbols, {RelationshipCount} relationships, {DiagnosticCount} diagnostics in {ElapsedMs} ms",
                projectCount,
                commitSha,
                symbolCount,
                relationshipCount,
                diagnosticCount,
                elapsedMs);
        }

        return result;
    }

    private static string? WorkspaceDiagnosticPath(string message, IReadOnlyDictionary<string, string> projectPathIndex)
    {
        const string suffix = ".csproj";
        var searchStart = 0;
        while (true)
        {
            var index = message.IndexOf(suffix, searchStart, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return null;
            }

            var start = index;
            while (start > 0 && message[start - 1] is not (' ' or '"' or '\'' or ':' or '(' or '['))
            {
                start--;
            }

            var candidate = message[start..(index + suffix.Length)].Replace('\\', '/');
            foreach (var (key, relativePath) in projectPathIndex)
            {
                if (candidate.EndsWith(key, StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith(candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return relativePath;
                }
            }

            searchStart = index + suffix.Length;
        }
    }

    private static async Task<Project?> OpenProjectAsync(
        MSBuildWorkspace workspace,
        DiscoveredProject project,
        ExtractionBuilder builder,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var loaded = workspace.CurrentSolution.Projects
            .Where(p => string.Equals(p.FilePath, project.FullPath, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .FirstOrDefault();
        if (loaded is null)
        {
            try
            {
                await workspace.OpenProjectAsync(project.FullPath, cancellationToken: cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Project {ProjectPath} could not be loaded; its symbols are skipped", project.RelativePath);
                builder.AddDiagnostic(new AnalysisDiagnostic(AnalysisSeverity.Error, "project-load-failed", ex.Message, project.RelativePath, null));
                return null;
            }

            loaded = workspace.CurrentSolution.Projects
                .Where(p => string.Equals(p.FilePath, project.FullPath, StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .FirstOrDefault();
        }

        if (loaded is null)
        {
            builder.AddDiagnostic(new AnalysisDiagnostic(
                AnalysisSeverity.Error,
                "project-load-failed",
                "The project did not load; see the workspace diagnostics for the reason.",
                project.RelativePath,
                null));
        }

        return loaded;
    }
}

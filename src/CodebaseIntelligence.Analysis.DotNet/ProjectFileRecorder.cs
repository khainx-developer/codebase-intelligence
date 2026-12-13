using System.Xml;
using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Analysis.DotNet;

/// <summary>
/// Records a project, its packages and its project references from the project file. Runs before the workspace
/// load, so a project that cannot load still appears in the graph with its declared dependencies.
/// </summary>
internal static class ProjectFileRecorder
{
    internal const string ExtractionMethod = "msbuild-project-xml";

    public static void Record(
        ExtractionBuilder builder,
        string rootPath,
        DiscoveredProject project,
        IReadOnlyDictionary<string, string> projectKeys)
    {
        var projectKey = projectKeys[project.RelativePath];
        var assetsPath = Path.Combine(Path.GetDirectoryName(project.FullPath)!, "obj", "project.assets.json");
        if (!File.Exists(assetsPath))
        {
            builder.AddDiagnostic(new AnalysisDiagnostic(
                AnalysisSeverity.Warning,
                "project-not-restored",
                "The project has no obj/project.assets.json; NuGet restore was not performed.",
                project.RelativePath,
                null));
        }

        ProjectFileFacts? facts = null;
        try
        {
            facts = ProjectFileReader.Read(project.FullPath);
        }
        catch (Exception ex) when (ex is XmlException or IOException or UnauthorizedAccessException)
        {
            builder.AddDiagnostic(new AnalysisDiagnostic(
                AnalysisSeverity.Error,
                "project-file-unreadable",
                ex.Message,
                project.RelativePath,
                null));
        }

        var rootLine = facts?.RootLine ?? 1;
        builder.AddSymbol(
            projectKey,
            Path.GetFileNameWithoutExtension(project.RelativePath),
            project.RelativePath,
            SymbolKind.Project,
            null,
            null,
            null,
            builder.Reference(project.RelativePath, rootLine, rootLine),
            ExtractionMethod);

        if (facts is null)
        {
            return;
        }

        var directory = Path.GetDirectoryName(project.FullPath)!;
        foreach (var reference in facts.ProjectReferences)
        {
            if (HasMsBuildProperty(reference.Include) || !TryResolve(directory, reference.Include, out var targetFullPath))
            {
                builder.AddDiagnostic(new AnalysisDiagnostic(
                    AnalysisSeverity.Info,
                    "unresolved-project-reference",
                    $"Project reference '{reference.Include}' could not be resolved to a path.",
                    project.RelativePath,
                    reference.Line));
                continue;
            }

            var targetRelative = RepositoryPaths.Relative(rootPath, targetFullPath);
            var targetKey = projectKeys.TryGetValue(targetRelative, out var repositoryProjectKey)
                ? repositoryProjectKey
                : ExtractionKeys.ProjectFile(targetRelative);
            builder.AddRelationship(
                projectKey,
                RelationshipType.DependsOn,
                targetKey,
                Confidence.High,
                builder.Reference(project.RelativePath, reference.Line, reference.Line),
                ExtractionMethod);
        }

        foreach (var package in facts.PackageReferences)
        {
            if (HasMsBuildProperty(package.Name))
            {
                builder.AddDiagnostic(new AnalysisDiagnostic(
                    AnalysisSeverity.Info,
                    "unresolved-package-reference",
                    $"Package reference '{package.Name}' uses an MSBuild property and was not resolved.",
                    project.RelativePath,
                    package.Line));
                continue;
            }

            var packageKey = ExtractionKeys.Package(package.Name);
            var evidence = builder.Reference(project.RelativePath, package.Line, package.Line);
            builder.AddSymbol(packageKey, package.Name, package.Name, SymbolKind.Package, null, package.Version, null, evidence, ExtractionMethod);
            builder.AddRelationship(projectKey, RelationshipType.DependsOn, packageKey, Confidence.High, evidence, ExtractionMethod);
        }
    }

    private static bool HasMsBuildProperty(string value) => value.Contains('$') || value.Contains('%');

    private static bool TryResolve(string directory, string include, out string fullPath)
    {
        try
        {
            fullPath = Path.GetFullPath(Path.Combine(directory, include.Replace('\\', Path.DirectorySeparatorChar)));
            return true;
        }
        catch (ArgumentException)
        {
            fullPath = string.Empty;
            return false;
        }
    }
}

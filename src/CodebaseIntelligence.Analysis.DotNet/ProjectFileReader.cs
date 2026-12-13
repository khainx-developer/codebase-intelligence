using System.Xml;
using System.Xml.Linq;

namespace CodebaseIntelligence.Analysis.DotNet;

internal sealed record ProjectReferenceFact(string Include, int Line);

internal sealed record PackageReferenceFact(string Name, string? Version, int Line);

internal sealed record ProjectFileFacts(
    int RootLine,
    IReadOnlyList<ProjectReferenceFact> ProjectReferences,
    IReadOnlyList<PackageReferenceFact> PackageReferences);

/// <summary>
/// Reads references from the project file text itself. Central package versions and restore output are not needed,
/// so the dependency graph does not depend on whether the workspace could load the project.
/// </summary>
internal static class ProjectFileReader
{
    /// <exception cref="XmlException">The file is not well-formed XML.</exception>
    public static ProjectFileFacts Read(string fullPath)
    {
        var document = XDocument.Load(fullPath, LoadOptions.SetLineInfo);
        var root = document.Root ?? throw new XmlException("The project file has no root element.");
        var projectReferences = new List<ProjectReferenceFact>();
        var packageReferences = new List<PackageReferenceFact>();
        foreach (var element in root.Descendants())
        {
            var line = ((IXmlLineInfo)element).LineNumber;
            var include = element.Attribute("Include")?.Value;
            if (string.IsNullOrWhiteSpace(include))
            {
                continue;
            }

            switch (element.Name.LocalName)
            {
                case "ProjectReference":
                    projectReferences.Add(new ProjectReferenceFact(include, line));
                    break;
                case "PackageReference":
                    var version = element.Attribute("Version")?.Value;
                    packageReferences.Add(new PackageReferenceFact(include, string.IsNullOrWhiteSpace(version) ? null : version, line));
                    break;
            }
        }

        return new ProjectFileFacts(((IXmlLineInfo)root).LineNumber, projectReferences, packageReferences);
    }
}

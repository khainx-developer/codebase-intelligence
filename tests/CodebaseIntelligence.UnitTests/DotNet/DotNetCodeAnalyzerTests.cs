using System.Collections;
using System.Reflection;
using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Logging.Abstractions;

namespace CodebaseIntelligence.UnitTests.DotNet;

public sealed class DotNetCodeAnalyzerTests(SampleAnalysisFixture fixture) : IClassFixture<SampleAnalysisFixture>
{
    [Fact]
    public async Task Nameof_expressions_are_not_reported_as_unresolved_calls_or_types()
    {
        var result = await fixture.RepositoryACommit1;

        Assert.DoesNotContain(
            result.Diagnostics,
            d => d.Path == "Core/NameofSample.cs" && (d.Code == "unresolved-call" || d.Code == "unresolved-type"));
    }

    [Theory]
    [InlineData("NU1901: Package 'Newtonsoft.Json' 11.0.2 has a known low severity vulnerability.")]
    [InlineData("NU1902: Package 'Newtonsoft.Json' 11.0.2 has a known moderate severity vulnerability.")]
    [InlineData("NU1903: Package 'Newtonsoft.Json' 11.0.2 has a known high severity vulnerability.")]
    [InlineData("NU1904: Package 'Newtonsoft.Json' 11.0.2 has a known critical severity vulnerability.")]
    public void NuGet_audit_findings_are_warnings_not_errors(string message) =>
        Assert.Equal(AnalysisSeverity.Warning, WorkspaceDiagnosticSeverity.For(isFailure: true, message));

    [Fact]
    public void Project_load_failures_remain_errors() =>
        Assert.Equal(AnalysisSeverity.Error, WorkspaceDiagnosticSeverity.For(isFailure: true, "The project could not be loaded."));

    [Fact]
    public void Abstractions_contract_is_language_neutral_and_dotnet_stays_inward()
    {
        var abstractions = typeof(CodeExtractionResult).Assembly;
        foreach (var type in abstractions.GetExportedTypes())
        {
            Assert.DoesNotContain(
                type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
                    .SelectMany(member => MemberTypeSignatures(member)),
                signature => signature.Contains("Microsoft.CodeAnalysis", StringComparison.Ordinal));
        }

        Assert.NotNull(typeof(CodeExtractionResult).GetProperty(nameof(CodeExtractionResult.Symbols)));
        Assert.NotNull(typeof(CodeExtractionResult).GetProperty(nameof(CodeExtractionResult.Relationships)));
        Assert.NotNull(typeof(CodeExtractionResult).GetProperty(nameof(CodeExtractionResult.Diagnostics)));

        string[] forbidden =
        [
            "CodebaseIntelligence.Application",
            "CodebaseIntelligence.Infrastructure",
            "CodebaseIntelligence.Ingestion",
            "CodebaseIntelligence.Connectors",
        ];

        foreach (var reference in typeof(DotNetCodeAnalyzer).Assembly.GetReferencedAssemblies())
        {
            Assert.All(forbidden, name => Assert.NotEqual(name, reference.Name, StringComparer.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Workspace_failed_event_is_not_used()
    {
        var analyzerDir = Path.Combine(RepositoryRoot(), "src", "CodebaseIntelligence.Analysis.DotNet");
        foreach (var file in Directory.EnumerateFiles(analyzerDir, "*.cs", SearchOption.AllDirectories))
        {
            Assert.DoesNotContain("WorkspaceFailed +=", File.ReadAllText(file), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Repeated_runs_are_deterministic()
    {
        var first = await fixture.RepositoryACommit1;
        var second = await fixture.RepositoryACommit1SecondRun;

        Assert.Equal(first.Symbols, second.Symbols);
        Assert.Equal(first.Relationships, second.Relationships);
        Assert.Equal(first.Diagnostics, second.Diagnostics);
    }

    [Fact]
    public async Task Repository_id_changes_symbol_ids()
    {
        var repositoryA = await fixture.RepositoryACommit1;
        var repositoryB = await fixture.RepositoryBCommit1;
        var keys = repositoryA.Symbols.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);

        foreach (var key in keys)
        {
            var symbolA = repositoryA.Symbols.Single(s => s.Key == key);
            var symbolB = repositoryB.Symbols.Single(s => s.Key == key);
            Assert.NotEqual(symbolA.Id, symbolB.Id);
        }
    }

    [Fact]
    public async Task Commit_sha_changes_only_evidence()
    {
        var first = await fixture.RepositoryACommit1;
        var second = await fixture.RepositoryACommit2;

        Assert.Equal(
            first.Symbols.Select(s => (s.Id, s.Key)),
            second.Symbols.Select(s => (s.Id, s.Key)));
        Assert.Equal(
            first.Relationships.Select(r => (r.Id, r.SourceId, r.Type, r.TargetSymbolId, r.TargetExternalKey)),
            second.Relationships.Select(r => (r.Id, r.SourceId, r.Type, r.TargetSymbolId, r.TargetExternalKey)));

        Assert.All(first.Symbols, s => Assert.Equal(SampleAnalysisFixture.CommitSha1, s.Evidence.CommitSha));
        Assert.All(second.Symbols, s => Assert.Equal(SampleAnalysisFixture.CommitSha2, s.Evidence.CommitSha));
        Assert.All(first.Relationships, r => Assert.Equal(SampleAnalysisFixture.CommitSha1, r.Evidence.CommitSha));
        Assert.All(second.Relationships, r => Assert.Equal(SampleAnalysisFixture.CommitSha2, r.Evidence.CommitSha));
    }

    [Fact]
    public async Task Every_symbol_and_relationship_has_complete_evidence()
    {
        var result = await fixture.RepositoryACommit1;

        Assert.All(result.Symbols, symbol =>
        {
            Assert.Equal(SampleAnalysisFixture.RepositoryA, symbol.Evidence.RepositoryId);
            Assert.False(string.IsNullOrWhiteSpace(symbol.Evidence.CommitSha));
            Assert.False(string.IsNullOrWhiteSpace(symbol.Evidence.Path));
            Assert.InRange(symbol.Evidence.StartLine, 1, symbol.Evidence.EndLine);
        });

        Assert.All(result.Relationships, relationship =>
        {
            Assert.Equal(SampleAnalysisFixture.RepositoryA, relationship.Evidence.RepositoryId);
            Assert.False(string.IsNullOrWhiteSpace(relationship.Evidence.CommitSha));
            Assert.False(string.IsNullOrWhiteSpace(relationship.Evidence.Path));
            Assert.InRange(relationship.Evidence.StartLine, 1, relationship.Evidence.EndLine);
        });
    }

    [Fact]
    public async Task Fixture_symbols_have_expected_paths_and_line_spans()
    {
        var symbols = (await fixture.RepositoryACommit1).Symbols.ToDictionary(s => (s.Kind, s.Key));

        void AssertEvidence(SymbolKind kind, string key, string path, int startLine, int endLine)
        {
            var symbol = symbols[(kind, key)];
            Assert.Equal(path, symbol.Evidence.Path);
            Assert.Equal(startLine, symbol.Evidence.StartLine);
            Assert.Equal(endLine, symbol.Evidence.EndLine);
        }

        AssertEvidence(SymbolKind.Project, "project:Core/Core.csproj", "Core/Core.csproj", 1, 1);
        var domainNamespace = symbols[(SymbolKind.Namespace, "N:Core.Domain")];
        Assert.Equal("Core/Domain/Address.cs", domainNamespace.Evidence.Path);
        Assert.Equal(1, domainNamespace.Evidence.StartLine);
        Assert.Equal(3, domainNamespace.Evidence.EndLine);
        AssertEvidence(SymbolKind.Class, "T:Core.Domain.Customer", "Core/Domain/Customer.cs", 3, 10);
        AssertEvidence(SymbolKind.Interface, "T:Core.Domain.IRepository`1", "Core/Domain/IRepository.cs", 3, 6);
        AssertEvidence(SymbolKind.Struct, "T:Core.Domain.Money", "Core/Domain/Money.cs", 3, 6);
        AssertEvidence(SymbolKind.Enum, "T:Core.Domain.CustomerStatus", "Core/Domain/CustomerStatus.cs", 3, 3);
        AssertEvidence(SymbolKind.Record, "T:Core.Domain.Address", "Core/Domain/Address.cs", 3, 3);
        AssertEvidence(SymbolKind.Constructor, "M:Core.Domain.Customer.#ctor(System.String)", "Core/Domain/Customer.cs", 5, 5);
        AssertEvidence(SymbolKind.Method, "M:Core.Formatter.Format(System.String)", "Core/Formatter.cs", 5, 5);
        AssertEvidence(SymbolKind.Property, "P:Core.Domain.Customer.Name", "Core/Domain/Customer.cs", 7, 7);
        AssertEvidence(SymbolKind.Field, "F:Core.Domain.CustomerRepository._items", "Core/Domain/CustomerRepository.cs", 5, 5);
        AssertEvidence(SymbolKind.Test, "M:Tests.CustomerTests.FormatterTrims", "Tests/CustomerTests.cs", 7, 8);
    }

    [Fact]
    public async Task Fixture_includes_every_symbol_kind_and_project()
    {
        var symbols = await fixture.RepositoryACommit1;
        var byKey = symbols.Symbols.ToDictionary(s => s.Key, StringComparer.Ordinal);

        foreach (var (key, kind, qualified) in new (string Key, SymbolKind Kind, string Qualified)[]
        {
            ("project:Core/Core.csproj", SymbolKind.Project, "Core/Core.csproj"),
            ("project:App/App.csproj", SymbolKind.Project, "App/App.csproj"),
            ("project:Tests/Tests.csproj", SymbolKind.Project, "Tests/Tests.csproj"),
            ("N:Core.Domain", SymbolKind.Namespace, "Core.Domain"),
            ("T:Core.Domain.Customer", SymbolKind.Class, "Core.Domain.Customer"),
            ("T:Core.Domain.IRepository`1", SymbolKind.Interface, "Core.Domain.IRepository<T>"),
            ("T:Core.Domain.Money", SymbolKind.Struct, "Core.Domain.Money"),
            ("T:Core.Domain.CustomerStatus", SymbolKind.Enum, "Core.Domain.CustomerStatus"),
            ("T:Core.Domain.Address", SymbolKind.Record, "Core.Domain.Address"),
            ("M:Core.Domain.Customer.#ctor(System.String)", SymbolKind.Constructor, "Core.Domain.Customer.Customer"),
            ("M:Core.Formatter.Format(System.String)", SymbolKind.Method, "Core.Formatter.Format"),
            ("P:Core.Domain.Customer.Name", SymbolKind.Property, "Core.Domain.Customer.Name"),
            ("F:Core.Domain.CustomerRepository._items", SymbolKind.Field, "Core.Domain.CustomerRepository._items"),
            ("M:Tests.CustomerTests.FormatterTrims", SymbolKind.Test, "Tests.CustomerTests.FormatterTrims"),
        })
        {
            Assert.Equal(kind, byKey[key].Kind);
            Assert.Equal(qualified, byKey[key].QualifiedName);
        }
    }

    [Fact]
    public async Task Test_methods_are_detected_and_plain_methods_are_not()
    {
        var byKey = (await fixture.RepositoryACommit1).Symbols.ToDictionary(s => s.Key, StringComparer.Ordinal);

        Assert.Equal(SymbolKind.Test, byKey["M:Tests.CustomerTests.FormatterTrims"].Kind);
        Assert.Equal(SymbolKind.Test, byKey["M:Tests.CustomerTests.TheoryExample(System.String)"].Kind);
        Assert.Equal(SymbolKind.Method, byKey["M:Tests.CustomerTests.PlainMethod"].Kind);
    }

    [Fact]
    public async Task Relationships_cover_every_required_edge_kind()
    {
        var edges = Edges(await fixture.RepositoryACommit1);

        Assert.Contains(("project:Core/Core.csproj", RelationshipType.Defines, "T:Core.Domain.Customer"), edges);
        Assert.Contains(("project:Core/Core.csproj", RelationshipType.Contains, "N:Core.Domain"), edges);
        Assert.Contains(("T:Core.Domain.CustomerRepository", RelationshipType.Implements, "T:Core.Domain.IRepository`1"), edges);
        Assert.Contains(("T:Core.Domain.Customer", RelationshipType.Inherits, "T:Core.Domain.Entity"), edges);
        Assert.Contains(("T:Core.Domain.IReadRepository`1", RelationshipType.Inherits, "T:Core.Domain.IRepository`1"), edges);
        Assert.Contains(("M:Core.Domain.Customer.ToString", RelationshipType.Overrides, "M:System.Object.ToString"), edges);
        Assert.Contains(("M:Core.Domain.Customer.ToString", RelationshipType.Calls, "M:Core.Formatter.Format(System.String)"), edges);
        Assert.Contains(("M:Core.Domain.CustomerRepository.Find(System.Int32)", RelationshipType.References, "T:Core.Domain.Customer"), edges);
        Assert.Contains(("project:App/App.csproj", RelationshipType.DependsOn, "project:Core/Core.csproj"), edges);
        Assert.Contains(("project:App/App.csproj", RelationshipType.DependsOn, "package:newtonsoft.json"), edges);
    }

    [Fact]
    public async Task Fixture_declared_calls_use_high_confidence()
    {
        var result = await fixture.RepositoryACommit1;
        var formatterId = result.Symbols.Single(s => s.Key == "M:Core.Formatter.Format(System.String)").Id;
        var call = result.Relationships.First(
            r => r.Type == RelationshipType.Calls && r.TargetSymbolId == formatterId);

        Assert.Equal(Confidence.High, call.Confidence);
    }

    [Fact]
    public async Task Unresolved_references_become_diagnostics_and_do_not_create_phantom_targets()
    {
        var result = await fixture.RepositoryACommit1;

        Assert.Contains(
            result.Diagnostics,
            d => d.Severity >= AnalysisSeverity.Warning
                 && !string.IsNullOrWhiteSpace(d.Code)
                 && d.Path == "Core/Unresolved.cs"
                 && d.Line >= 1);

        Assert.DoesNotContain(result.Relationships, r => r.TargetExternalKey?.Contains("MissingType", StringComparison.Ordinal) == true);
        Assert.Contains(result.Symbols, s => s.Key == "T:Core.Domain.Customer");
    }

    [Fact]
    public async Task Broken_project_yields_error_and_other_projects_still_load()
    {
        var result = await fixture.RepositoryACommit1;

        Assert.Contains(
            result.Diagnostics,
            d => d.Severity == AnalysisSeverity.Error && d.Path == "Broken/Broken.csproj");
        Assert.Contains(result.Symbols, s => s.Key == "project:Core/Core.csproj");
        Assert.Contains(result.Symbols, s => s.Key == "project:App/App.csproj");
        Assert.Contains(result.Symbols, s => s.Key == "project:Tests/Tests.csproj");
    }

    [Fact]
    public async Task Relationship_targets_are_symbol_or_external_but_never_both()
    {
        var result = await fixture.RepositoryACommit1;
        var keys = result.Symbols.ToDictionary(s => s.Id, s => s.Key);

        Assert.All(
            result.Relationships,
            r => Assert.True(r.TargetSymbolId is not null ^ !string.IsNullOrEmpty(r.TargetExternalKey)));

        var framework = result.Relationships.First(
            r => r.TargetExternalKey == "M:System.Object.ToString" && r.Type == RelationshipType.Overrides);
        Assert.Null(framework.TargetSymbolId);

        var internalCall = result.Relationships.First(
            r => r.TargetSymbolId is not null && r.Type == RelationshipType.Calls && keys[r.TargetSymbolId!.Value] == "M:Core.Formatter.Format(System.String)");
        Assert.True(string.IsNullOrEmpty(internalCall.TargetExternalKey));
    }

    [Fact]
    public async Task Parent_ids_point_at_declared_symbols_only()
    {
        var result = await fixture.RepositoryACommit1;
        var ids = result.Symbols.Select(s => s.Id).ToHashSet();

        Assert.All(result.Symbols.Where(s => s.ParentId is not null), s => Assert.Contains(s.ParentId!.Value, ids));

        var domain = result.Symbols.Single(s => s.Key == "N:Core.Domain");
        Assert.Equal(result.Symbols.Single(s => s.Key == "N:Core").Id, domain.ParentId);
    }

    [Fact]
    public async Task Generated_files_produce_no_symbols_or_relationships()
    {
        var result = await fixture.RepositoryACommit1;
        var generatedPaths = new[] { "Core/Generated/Sample.g.cs", "Core/Generated/AutoGenHeader.cs" };

        Assert.DoesNotContain(result.Symbols, s => generatedPaths.Contains(s.Evidence.Path));
        Assert.DoesNotContain(result.Relationships, r => generatedPaths.Contains(r.Evidence.Path));
        Assert.DoesNotContain(result.Symbols, s => s.Key is "T:Core.Generated.GeneratedSample" or "T:Core.Generated.AutoGeneratedType");
    }

    [Fact]
    public async Task Cancelled_token_throws_before_analysis_returns()
    {
        var analyzer = new DotNetCodeAnalyzer(NullLogger<DotNetCodeAnalyzer>.Instance, TimeProvider.System);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            analyzer.AnalyzeAsync(
                new CodeAnalysisRequest(SampleAnalysisFixture.RepositoryA, SampleAnalysisFixture.SampleRoot(), SampleAnalysisFixture.CommitSha1),
                cts.Token));
    }

    [Fact]
    public async Task Missing_repository_root_throws_even_when_token_is_cancelled()
    {
        var analyzer = new DotNetCodeAnalyzer(NullLogger<DotNetCodeAnalyzer>.Instance, TimeProvider.System);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            analyzer.AnalyzeAsync(
                new CodeAnalysisRequest(
                    SampleAnalysisFixture.RepositoryA,
                    Path.Combine(SampleAnalysisFixture.SampleRoot(), "does-not-exist"),
                    SampleAnalysisFixture.CommitSha1),
                cts.Token));
    }

    [Fact]
    public async Task Unrestored_projects_are_reported_without_creating_obj_folders()
    {
        var result = await fixture.RepositoryACommit1;

        Assert.Contains(result.Diagnostics, d => d.Code == "project-not-restored" && d.Path == "Core/Core.csproj");
        Assert.False(File.Exists(Path.Combine(SampleAnalysisFixture.SampleRoot(), "Core", "obj", "project.assets.json")));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(SampleAnalysisFixture.SampleRoot());
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CodebaseIntelligence.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("The repository root was not found.");
    }

    private static IEnumerable<string> MemberTypeSignatures(MemberInfo member) =>
        member switch
        {
            MethodInfo method => method.GetParameters().Select(p => p.ParameterType.FullName ?? string.Empty)
                .Prepend(method.ReturnType.FullName ?? string.Empty),
            PropertyInfo property => [property.PropertyType.FullName ?? string.Empty],
            FieldInfo field => [field.FieldType.FullName ?? string.Empty],
            EventInfo eventInfo => [eventInfo.EventHandlerType?.FullName ?? string.Empty],
            _ => [],
        };

    private static HashSet<(string Source, RelationshipType Type, string Target)> Edges(CodeExtractionResult result)
    {
        var keys = result.Symbols.ToDictionary(s => s.Id, s => s.Key);
        return result.Relationships
            .Select(r => (Source: keys[r.SourceId], Type: r.Type, Target: r.TargetSymbolId is { } id ? keys[id] : r.TargetExternalKey!))
            .ToHashSet();
    }
}

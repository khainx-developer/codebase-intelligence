using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.TypeScript;

public sealed class TypeScriptCodeAnalyzerTests(TypeScriptSampleFixture fixture) : IClassFixture<TypeScriptSampleFixture>
{
    [Fact]
    public async Task Function_declaration_is_one_Function_symbol()
    {
        var symbol = (await fixture.RepositoryACommit1).Symbols.Single(
            s => s.Kind == SymbolKind.Function && s.Name == "f");

        Assert.Equal("ts:a.ts#f", symbol.Key);
        Assert.Equal(SourceLanguage.TypeScript, symbol.Language);
        Assert.Equal("a.ts", symbol.Evidence.Path);
        Assert.Equal(1, symbol.Evidence.StartLine);
        Assert.Equal(1, symbol.Evidence.EndLine);
    }

    [Fact]
    public async Task Class_members_have_the_class_as_parent()
    {
        var classSymbol = (await fixture.RepositoryACommit1).Symbols.Single(s => s.Key == "ts:class.ts#C");
        var method = (await fixture.RepositoryACommit1).Symbols.Single(s => s.Kind == SymbolKind.Method);
        var ctor = (await fixture.RepositoryACommit1).Symbols.Single(s => s.Kind == SymbolKind.Constructor);

        Assert.Equal(classSymbol.Id, method.ParentId);
        Assert.Equal(classSymbol.Id, ctor.ParentId);
        Assert.Equal(4, method.Evidence.StartLine);
        Assert.Equal(2, ctor.Evidence.StartLine);
    }

    [Fact]
    public async Task Every_analyzed_file_has_a_Module_symbol_and_every_other_symbol_has_a_parent()
    {
        var result = await fixture.RepositoryACommit1;
        var modulePaths = result.Symbols.Where(s => s.Kind == SymbolKind.Module).Select(s => s.Evidence.Path).ToHashSet();
        foreach (var path in new[] { "a.ts", "b.ts", "class.ts", "const-fn.ts", "broken.ts" })
        {
            Assert.Contains(path, modulePaths);
        }

        var symbolIds = result.Symbols.Select(s => s.Id).ToHashSet();
        foreach (var symbol in result.Symbols.Where(s => s.Kind is not (SymbolKind.Module or SymbolKind.Project or SymbolKind.Package)))
        {
            Assert.NotNull(symbol.ParentId);
            Assert.Contains(symbol.ParentId!.Value, symbolIds);
        }
    }

    [Fact]
    public async Task Const_arrow_function_is_a_Function()
    {
        var symbol = (await fixture.RepositoryACommit1).Symbols.Single(s => s.Name == "h");
        Assert.Equal(SymbolKind.Function, symbol.Kind);
        var module = (await fixture.RepositoryACommit1).Symbols.Single(s => s.Key == "module:const-fn.ts");
        Assert.Equal(
            module.Id,
            (await fixture.RepositoryACommit1).Relationships
                .Single(r => r.Type == RelationshipType.Contains && r.TargetSymbolId == symbol.Id)
                .SourceId);
    }

    [Fact]
    public async Task Excluded_files_produce_no_symbols()
    {
        var result = await fixture.RepositoryACommit1;
        Assert.DoesNotContain(result.Symbols, s => s.Evidence.Path is "dist/skipped.js" or "types.d.ts" or "generated.ts");

        var copyRoot = Path.Combine(Path.GetTempPath(), "ts-fixture-" + Guid.NewGuid().ToString("N"));
        try
        {
            CopyDirectory(TypeScriptTestHost.SampleRoot(), copyRoot);
            Directory.CreateDirectory(Path.Combine(copyRoot, "node_modules", "ignored"));
            await File.WriteAllTextAsync(
                Path.Combine(copyRoot, "node_modules", "ignored", "x.ts"),
                "export const x = 1;",
                TestContext.Current.CancellationToken);
            var analyzer = TypeScriptTestHost.CreateAnalyzer();
            var copyResult = await analyzer.AnalyzeAsync(
                new CodeAnalysisRequest(TypeScriptSampleFixture.RepositoryA, copyRoot, TypeScriptSampleFixture.CommitSha1),
                CancellationToken.None);
            Assert.DoesNotContain(copyResult.Symbols, s => s.Evidence.Path.Contains("node_modules", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(copyRoot))
            {
                Directory.Delete(copyRoot, recursive: true);
            }
        }
    }

    [Fact]
    public async Task Import_between_modules_produces_an_Imports_edge()
    {
        var result = await fixture.RepositoryACommit1;
        var bModule = result.Symbols.Single(s => s.Key == "module:b.ts").Id;
        var aModule = result.Symbols.Single(s => s.Key == "module:a.ts").Id;
        var edge = result.Relationships.Single(
            r => r.Type == RelationshipType.Imports && r.SourceId == bModule && r.TargetSymbolId == aModule);

        Assert.Equal(Origin.Deterministic, edge.Origin);
        Assert.Equal("b.ts", edge.Evidence.Path);
        Assert.Equal(1, edge.Evidence.StartLine);
    }

    [Fact]
    public async Task Missing_relative_import_and_external_package_become_external_keys()
    {
        var result = await fixture.RepositoryACommit1;
        var bModule = result.Symbols.Single(s => s.Key == "module:b.ts").Id;
        Assert.Contains(
            result.Relationships,
            r => r.SourceId == bModule && r.TargetSymbolId is null && r.TargetExternalKey == "module-file:nope");
        Assert.Contains(
            result.Relationships,
            r => r.SourceId == bModule && r.TargetSymbolId is null && r.TargetExternalKey == "npm:lodash");
        Assert.All(result.Relationships, r => Assert.True(r.TargetSymbolId is not null ^ !string.IsNullOrEmpty(r.TargetExternalKey)));
    }

    [Fact]
    public async Task Resolved_call_produces_a_High_confidence_Calls_edge()
    {
        var result = await fixture.RepositoryACommit1;
        var g = result.Symbols.Single(s => s.Key == "ts:b.ts#g");
        var f = result.Symbols.Single(s => s.Key == "ts:a.ts#f");
        var call = result.Relationships.Single(r => r.Type == RelationshipType.Calls && r.SourceId == g.Id && r.TargetSymbolId == f.Id);

        Assert.Equal(Confidence.High, call.Confidence);
        Assert.Equal("b.ts", call.Evidence.Path);
        Assert.Equal(6, call.Evidence.StartLine);
    }

    [Fact]
    public async Task Unresolvable_call_produces_a_diagnostic_and_no_edge()
    {
        var result = await fixture.RepositoryACommit1;
        Assert.Contains(
            result.Diagnostics,
            d => d.Severity >= AnalysisSeverity.Warning
                 && !string.IsNullOrWhiteSpace(d.Code)
                 && d.Path == "b.ts"
                 && d.Line >= 1);
        Assert.DoesNotContain(result.Relationships, r => r.TargetExternalKey?.Contains("anyVal", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Syntax_error_is_isolated()
    {
        var result = await fixture.RepositoryACommit1;
        Assert.Contains(result.Diagnostics, d => d.Path == "broken.ts" && d.Line >= 1);
        Assert.Contains(result.Symbols, s => s.Key == "module:broken.ts");
        Assert.DoesNotContain(result.Symbols, s => s.Evidence.Path == "broken.ts" && s.Kind == SymbolKind.Function);
        Assert.Contains(result.Symbols, s => s.Key == "ts:a.ts#f");
    }

    [Fact]
    public async Task Package_json_dependencies_produce_DependsOn_edges()
    {
        var result = await fixture.RepositoryACommit1;
        var project = result.Symbols.Single(s => s.Kind == SymbolKind.Project);
        var package = result.Symbols.Single(s => s.Kind == SymbolKind.Package);
        Assert.Equal("lodash", package.Name);
        Assert.Equal("4.17.21", package.Signature);
        Assert.Null(project.ParentId);
        Assert.Null(package.ParentId);
        Assert.Contains(
            result.Relationships,
            r => r.Type == RelationshipType.DependsOn && r.SourceId == project.Id && r.TargetSymbolId == package.Id);
    }

    [Fact]
    public async Task Evidence_is_complete_and_well_formed()
    {
        var result = await fixture.RepositoryACommit1;
        Assert.All(result.Symbols, s =>
        {
            Assert.Equal(TypeScriptSampleFixture.RepositoryA, s.Evidence.RepositoryId);
            Assert.Equal(TypeScriptSampleFixture.CommitSha1, s.Evidence.CommitSha);
            Assert.False(string.IsNullOrWhiteSpace(s.Evidence.Path));
            Assert.InRange(s.Evidence.StartLine, 1, s.Evidence.EndLine);
        });
        Assert.All(result.Relationships, r =>
        {
            Assert.Equal(TypeScriptSampleFixture.RepositoryA, r.Evidence.RepositoryId);
            Assert.Equal(TypeScriptSampleFixture.CommitSha1, r.Evidence.CommitSha);
            Assert.InRange(r.Evidence.StartLine, 1, r.Evidence.EndLine);
        });
    }

    [Fact]
    public async Task Repository_id_changes_symbol_ids()
    {
        var a = await fixture.RepositoryACommit1;
        var b = await fixture.RepositoryBCommit1;
        foreach (var key in a.Symbols.Select(s => s.Key))
        {
            Assert.NotEqual(a.Symbols.Single(s => s.Key == key).Id, b.Symbols.Single(s => s.Key == key).Id);
        }
    }

    [Fact]
    public async Task Commit_sha_changes_only_evidence()
    {
        var first = await fixture.RepositoryACommit1;
        var second = await fixture.RepositoryACommit2;
        Assert.Equal(first.Symbols.Select(s => (s.Id, s.Key)), second.Symbols.Select(s => (s.Id, s.Key)));
        Assert.Equal(
            first.Relationships.Select(r => (r.Id, r.SourceId, r.Type, r.TargetSymbolId, r.TargetExternalKey)),
            second.Relationships.Select(r => (r.Id, r.SourceId, r.Type, r.TargetSymbolId, r.TargetExternalKey)));
        Assert.All(second.Symbols, s => Assert.Equal(TypeScriptSampleFixture.CommitSha2, s.Evidence.CommitSha));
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
    public async Task Exported_declarations_are_public()
    {
        var result = await fixture.RepositoryACommit1;
        foreach (var (name, kind) in new (string Name, SymbolKind Kind)[]
                 {
                     ("pub", SymbolKind.Function),
                     ("local", SymbolKind.Function),
                     ("dflt", SymbolKind.Function),
                     ("K", SymbolKind.Class),
                     ("f", SymbolKind.Function),
                     ("h", SymbolKind.Function),
                     ("C", SymbolKind.Class),
                 })
        {
            Assert.Equal("public", result.Symbols.Single(s => s.Name == name && s.Kind == kind).Accessibility);
        }
    }

    [Fact]
    public async Task Non_exported_top_level_declarations_are_private()
    {
        var result = await fixture.RepositoryACommit1;
        Assert.Equal("private", result.Symbols.Single(s => s.Key == "ts:exports.ts#hidden").Accessibility);
        Assert.Equal("private", result.Symbols.Single(s => s.Key == "ts:exports.ts#Hidden").Accessibility);
    }

    [Fact]
    public async Task Script_and_CommonJS_files_have_unknown_export_status()
    {
        var result = await fixture.RepositoryACommit1;
        var symbol = result.Symbols.Single(s => s.Key == "ts:cjs.js#s");
        Assert.Null(symbol.Accessibility);
        Assert.DoesNotContain(result.Diagnostics, d => d.Code == "invalid-output");
    }

    [Fact]
    public async Task Re_exports_produce_Imports_edges()
    {
        var result = await fixture.RepositoryACommit1;
        var reexportModule = result.Symbols.Single(s => s.Key == "module:reexport.ts").Id;
        var aModule = result.Symbols.Single(s => s.Key == "module:a.ts").Id;
        var edge = result.Relationships.Single(
            r => r.Type == RelationshipType.Imports && r.SourceId == reexportModule && r.TargetSymbolId == aModule);
        Assert.Equal(1, edge.Evidence.StartLine);
        Assert.DoesNotContain(result.Symbols, s => s.Evidence.Path == "reexport.ts" && s.Name is "ff" or "f");
    }

    [Fact]
    public async Task Npm_package_keys_do_not_collide_with_NuGet_keys()
    {
        var result = await fixture.RepositoryACommit1;
        var package = result.Symbols.Single(s => s.Kind == SymbolKind.Package);
        Assert.Equal("npm:lodash", package.Key);
        Assert.DoesNotContain(result.Symbols, s => s.Key.StartsWith("package:", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Relationships, r => r.TargetExternalKey?.StartsWith("package:", StringComparison.Ordinal) == true);
        Assert.NotEqual(
            SymbolId.For(TypeScriptSampleFixture.RepositoryA, "npm:lodash"),
            SymbolId.For(TypeScriptSampleFixture.RepositoryA, ExtractionKeys.Package("lodash")));
    }

    [Fact]
    public async Task Nested_function_declarations_are_not_symbols()
    {
        var result = await fixture.RepositoryACommit1;
        Assert.DoesNotContain(result.Symbols, s => s.Name == "inner");
        var outer = result.Symbols.Single(s => s.Key == "ts:nested.ts#outer");
        var f = result.Symbols.Single(s => s.Key == "ts:a.ts#f");
        Assert.Contains(
            result.Relationships,
            r => r.Type == RelationshipType.Calls && r.SourceId == outer.Id && r.TargetSymbolId == f.Id);
    }

    [Fact]
    public async Task Import_equals_require_is_an_Imports_edge()
    {
        var result = await fixture.RepositoryACommit1;
        var requireModule = result.Symbols.Single(s => s.Key == "module:require.ts").Id;
        var aModule = result.Symbols.Single(s => s.Key == "module:a.ts").Id;
        Assert.Contains(
            result.Relationships,
            r => r.Type == RelationshipType.Imports && r.SourceId == requireModule && r.TargetSymbolId == aModule);
    }

    [Fact]
    public async Task Calls_through_an_unresolved_import_add_no_per_call_warning()
    {
        var result = await fixture.RepositoryACommit1;
        Assert.Contains(result.Diagnostics, d => d.Code == "unresolved-import" && d.Path == "b.ts");
        Assert.DoesNotContain(result.Diagnostics, d => d.Code == "unresolved-call" && d.Path == "b.ts" && d.Line == 16);
        Assert.Contains(result.Diagnostics, d => d.Code == "unresolved-call" && d.Path == "b.ts" && d.Line == 12);
    }

    [Fact]
    public async Task Missing_repository_root_throws_even_when_token_is_cancelled()
    {
        var analyzer = TypeScriptTestHost.CreateAnalyzer();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<DirectoryNotFoundException>(() =>
            analyzer.AnalyzeAsync(
                new CodeAnalysisRequest(
                    TypeScriptSampleFixture.RepositoryA,
                    Path.Combine(TypeScriptTestHost.SampleRoot(), "missing"),
                    TypeScriptSampleFixture.CommitSha1),
                cts.Token));
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(directory.Replace(source, target, StringComparison.Ordinal));
        }

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = file.Replace(source, target, StringComparison.Ordinal);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }
}

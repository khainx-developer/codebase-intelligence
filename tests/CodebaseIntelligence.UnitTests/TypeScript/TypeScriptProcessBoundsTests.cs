using System.Diagnostics;
using System.Globalization;
using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Analysis.TypeScript;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.TypeScript;

public sealed class TypeScriptProcessBoundsTests
{
    [Fact]
    public async Task Timeout_kills_the_process_and_returns_an_Error_diagnostic()
    {
        var analyzer = TypeScriptTestHost.CreateAnalyzer(options =>
        {
            options.Timeout = TimeSpan.FromSeconds(1);
            options.ToolScriptPath = TypeScriptTestHost.StubPath("sleep-stub.js");
        });

        var sw = Stopwatch.StartNew();
        var result = await analyzer.AnalyzeAsync(
            new CodeAnalysisRequest(TypeScriptSampleFixture.RepositoryA, TypeScriptTestHost.SampleRoot(), TypeScriptSampleFixture.CommitSha1),
            CancellationToken.None);
        sw.Stop();

        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(6));
        Assert.Empty(result.Symbols);
        Assert.Contains(result.Diagnostics, d => d.Severity == AnalysisSeverity.Error && d.Code == "timeout");

        await AssertSleepStubIsGoneAsync();
    }

    private static async Task AssertSleepStubIsGoneAsync()
    {
        var pidFile = Path.Combine(TypeScriptTestHost.SampleRoot(), ".analyzer-sleep.pid");
        Assert.True(File.Exists(pidFile), "The sleep stub did not record its process id.");
        var pid = int.Parse(await File.ReadAllTextAsync(pidFile, TestContext.Current.CancellationToken), CultureInfo.InvariantCulture);
        File.Delete(pidFile);
        Assert.DoesNotContain(Process.GetProcesses(), p => p.Id == pid);
    }

    [Fact]
    public async Task Output_over_the_limit_is_aborted()
    {
        var limit = 4096;
        var analyzer = TypeScriptTestHost.CreateAnalyzer(options =>
        {
            options.MaxOutputBytes = limit;
            options.Timeout = TimeSpan.FromSeconds(10);
            options.ToolScriptPath = TypeScriptTestHost.StubPath("flood-stub.js");
        });

        var result = await analyzer.AnalyzeAsync(
            new CodeAnalysisRequest(TypeScriptSampleFixture.RepositoryA, TypeScriptTestHost.SampleRoot(), TypeScriptSampleFixture.CommitSha1),
            CancellationToken.None);

        Assert.Empty(result.Symbols);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal("output-too-large", diagnostic.Code);
        Assert.Contains(limit.ToString(CultureInfo.InvariantCulture), diagnostic.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_node_and_non_zero_exit_are_reported()
    {
        var missing = TypeScriptTestHost.CreateAnalyzer(options => options.NodePath = "node-executable-that-does-not-exist");
        var missingResult = await missing.AnalyzeAsync(
            new CodeAnalysisRequest(TypeScriptSampleFixture.RepositoryA, TypeScriptTestHost.SampleRoot(), TypeScriptSampleFixture.CommitSha1),
            CancellationToken.None);
        Assert.Contains(missingResult.Diagnostics, d => d.Code == "node-missing");

        var exitStub = TypeScriptTestHost.CreateAnalyzer(options => options.ToolScriptPath = TypeScriptTestHost.StubPath("exit-stub.js"));
        var exitResult = await exitStub.AnalyzeAsync(
            new CodeAnalysisRequest(TypeScriptSampleFixture.RepositoryA, TypeScriptTestHost.SampleRoot(), TypeScriptSampleFixture.CommitSha1),
            CancellationToken.None);
        Assert.Contains(exitResult.Diagnostics, d => d.Code == "node-exit" && d.Message.Contains("exited with code 7", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cancellation_throws_and_terminates_the_child()
    {
        var analyzer = TypeScriptTestHost.CreateAnalyzer(options =>
        {
            options.Timeout = TimeSpan.FromMinutes(5);
            options.ToolScriptPath = TypeScriptTestHost.StubPath("sleep-stub.js");
        });

        using var cts = new CancellationTokenSource();
        var analyzeTask = analyzer.AnalyzeAsync(
            new CodeAnalysisRequest(TypeScriptSampleFixture.RepositoryA, TypeScriptTestHost.SampleRoot(), TypeScriptSampleFixture.CommitSha1),
            cts.Token);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await analyzeTask);

        await AssertSleepStubIsGoneAsync();
    }

    [Fact]
    public async Task Root_path_is_passed_as_an_argument_without_a_shell()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "ts root &;dir", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        try
        {
            var analyzer = TypeScriptTestHost.CreateAnalyzer(options =>
                options.ToolScriptPath = TypeScriptTestHost.StubPath("argv-echo-stub.js"));
            await analyzer.AnalyzeAsync(
                new CodeAnalysisRequest(TypeScriptSampleFixture.RepositoryA, tempRoot, TypeScriptSampleFixture.CommitSha1),
                CancellationToken.None);

            var received = await File.ReadAllTextAsync(
                Path.Combine(tempRoot, ".received-root.txt"),
                TestContext.Current.CancellationToken);
            Assert.Equal(Path.GetFullPath(tempRoot), received);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void Options_validation()
    {
        var validator = new TypeScriptAnalyzerOptionsValidator();
        Assert.False(validator.Validate(null, new TypeScriptAnalyzerOptions { NodePath = "" }).Succeeded);
        Assert.False(validator.Validate(null, new TypeScriptAnalyzerOptions { ToolDirectory = ".", Timeout = TimeSpan.Zero }).Succeeded);
        Assert.False(validator.Validate(null, new TypeScriptAnalyzerOptions { ToolDirectory = ".", MaxOutputBytes = 0 }).Succeeded);

        var defaults = new TypeScriptAnalyzerOptions { ToolDirectory = TypeScriptTestHost.ToolDirectory };
        Assert.True(validator.Validate(null, defaults).Succeeded);
        Assert.Equal(TimeSpan.FromSeconds(120), defaults.Timeout);
        Assert.Equal(16 * 1024 * 1024, defaults.MaxOutputBytes);
    }
}

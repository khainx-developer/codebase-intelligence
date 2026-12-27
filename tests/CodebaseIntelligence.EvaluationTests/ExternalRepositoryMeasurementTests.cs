using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using CodebaseIntelligence.IntegrationTests.Support;

namespace CodebaseIntelligence.EvaluationTests;

// The repository under test, its queries and per-query results never enter git: this test reads them from paths in
// environment variables and writes only aggregate numbers to a folder the caller chooses (outside the repo or ignored).
[Collection(EvaluationPostgresSequence.Name)]
public sealed class ExternalRepositoryMeasurementTests(EvaluationPostgresFixture postgres)
{
    private const string RepoVariable = "EVAL_REPO_PATH";
    private const string QueriesVariable = "EVAL_QUERIES_FILE";
    private const string OutputVariable = "EVAL_OUTPUT_DIR";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Recall_at_10_for_hashing_and_bge_on_the_same_queries()
    {
        var repoPath = Environment.GetEnvironmentVariable(RepoVariable);
        var queriesFile = Environment.GetEnvironmentVariable(QueriesVariable);
        var teiUrl = RecallMeasurement.TeiUrl();
        if (string.IsNullOrWhiteSpace(repoPath) || string.IsNullOrWhiteSpace(queriesFile) || string.IsNullOrWhiteSpace(teiUrl))
        {
            Assert.Skip($"Set {RepoVariable}, {QueriesVariable} and {RecallMeasurement.TeiUrlVariable} to measure the repository.");
        }

        // File shape: [{ "text": "...", "expectedSymbols": ["..."] }]
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(queriesFile, Ct));
        var questions = doc.RootElement.EnumerateArray()
            .Select(q => new EvalQuestion(
                q.GetProperty("text").GetString()!,
                q.GetProperty("expectedSymbols").EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal)))
            .ToList();
        Assert.NotEmpty(questions);
        var sha = await HeadShaAsync(repoPath);

        var hashing = await MeasureAsync(repoPath, sha, questions, null);
        var model = RecallMeasurement.TeiModel();
        var bge = await MeasureAsync(repoPath, sha, questions, RecallMeasurement.TeiConfiguration(teiUrl, model));

        var summary = string.Create(
            CultureInfo.InvariantCulture,
            $"date={DateTime.UtcNow:yyyy-MM-dd} commit={sha} queries={questions.Count} hashing.recall@10={hashing:F3} bge.recall@10={bge:F3} bgeModel={model}");
        TestContext.Current.TestOutputHelper?.WriteLine(summary);
        var outputDir = Environment.GetEnvironmentVariable(OutputVariable);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
            await File.WriteAllTextAsync(Path.Combine(outputDir, "repository-recall.txt"), summary, Ct);
        }
    }

    private async Task<double> MeasureAsync(string repoPath, string sha, List<EvalQuestion> questions, IReadOnlyDictionary<string, string?>? config)
    {
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, repoPath, extraConfiguration: config);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, repoPath, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);
        return await RecallMeasurement.RecallAt10Async(host.ContextService, ws, questions, Ct);
    }

    private static async Task<string> HeadShaAsync(string repoPath)
    {
        var info = new ProcessStartInfo("git") { WorkingDirectory = repoPath, RedirectStandardOutput = true };
        info.ArgumentList.Add("rev-parse");
        info.ArgumentList.Add("HEAD");
        using var process = Process.Start(info)!;
        var sha = (await process.StandardOutput.ReadToEndAsync(Ct)).Trim();
        await process.WaitForExitAsync(Ct);
        return sha;
    }
}

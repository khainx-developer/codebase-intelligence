using System.Globalization;
using System.Text.Json;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;

namespace CodebaseIntelligence.EvaluationTests;

[Collection(EvaluationPostgresSequence.Name)]
public sealed class EmbeddingSweepTests(EvaluationPostgresFixture postgres)
{
    private const string OutputVariable = "EVAL_OUTPUT_DIR";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Min_vector_similarity_sweep_over_the_evaluation_set()
    {
        var teiUrl = RecallMeasurement.TeiUrl();
        if (string.IsNullOrWhiteSpace(teiUrl))
        {
            Assert.Skip($"Set {RecallMeasurement.TeiUrlVariable} to a running text-embeddings-inference server (docker compose --profile tei up -d tei) to run the sweep.");
        }

        var json = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Dataset", "questions.v1.json"), Ct);
        using var doc = JsonDocument.Parse(json);
        var floor = doc.RootElement.GetProperty("minRecallAt10").GetDouble();
        var questions = doc.RootElement.GetProperty("questions").EnumerateArray()
            .Select(q => new EvalQuestion(
                q.GetProperty("text").GetString()!,
                q.GetProperty("expectedSymbols").EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal)))
            .ToList();

        using var fixture = new GitFixtureRepo();
        QueryFixtures.WriteMinimalCSharp(fixture);
        var sha = fixture.Commit("fixtures");
        var threshold = new RecallMeasurement.TunableThreshold();
        await using var host = KnowledgeTestServices.Create(
            postgres.ConnectionString,
            fixture.Path,
            services => RecallMeasurement.MakeThresholdTunable(services, threshold),
            RecallMeasurement.TeiConfiguration(teiUrl, RecallMeasurement.TeiModel()));
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var rows = new List<(double Threshold, double Recall)>();
        foreach (var value in new[] { 0.0, 0.3, 0.4, 0.5, 0.55, 0.6, 0.65, 0.7, 0.75, 0.8 })
        {
            threshold.Value = value;
            rows.Add((value, await RecallMeasurement.RecallAt10Async(host.ContextService, ws, questions, Ct)));
        }

        var table = string.Join(
            Environment.NewLine,
            rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"minVectorSimilarity={r.Threshold:F2} recall@10={r.Recall:F3}")));
        TestContext.Current.TestOutputHelper?.WriteLine(table);
        var outputDir = Environment.GetEnvironmentVariable(OutputVariable);
        if (!string.IsNullOrWhiteSpace(outputDir))
        {
            Directory.CreateDirectory(outputDir);
            await File.WriteAllTextAsync(Path.Combine(outputDir, "min-vector-similarity-sweep.txt"), table, Ct);
        }

        Assert.True(rows.Max(r => r.Recall) >= floor, $"No swept value reaches the recall@10 floor {floor}.{Environment.NewLine}{table}");
    }
}

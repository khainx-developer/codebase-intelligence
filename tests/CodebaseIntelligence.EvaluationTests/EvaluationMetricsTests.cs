using System.Diagnostics;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.IntegrationTests;
using CodebaseIntelligence.IntegrationTests.Fixtures;
using CodebaseIntelligence.IntegrationTests.Support;

namespace CodebaseIntelligence.EvaluationTests;

[Collection(EvaluationPostgresSequence.Name)]
public sealed class EvaluationMetricsTests(EvaluationPostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Curated_questions_meet_recall_floor_and_emit_metrics()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Dataset", "questions.v1.json");
        var json = await File.ReadAllTextAsync(path, Ct);
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var floor = root.GetProperty("minRecallAt10").GetDouble();
        var questions = root.GetProperty("questions").EnumerateArray().ToList();
        Assert.True(questions.Count >= 20);

        using var fixture = new GitFixtureRepo();
        QueryFixtures.WriteMinimalCSharp(fixture);
        var sha = fixture.Commit("fixtures");
        await using var host = KnowledgeTestServices.Create(postgres.ConnectionString, fixture.Path);
        var (ws, repoId) = await KnowledgeTestServices.SeedWorkspaceAndRepoAsync(host, fixture.Path, Ct);
        await KnowledgeTestServices.RunIngestionSuccessAsync(host, ws, repoId, sha, Ct);
        await host.IndexPendingRepositoriesAsync(Ct);

        var context = host.ContextService;
        var hitsAt5 = 0;
        var hitsAt10 = 0;
        var reciprocalSum = 0.0;
        var tokens = new List<int>();
        var latencies = new List<double>();

        foreach (var q in questions)
        {
            Assert.True(q.TryGetProperty("expectedSymbols", out var exp) && exp.GetArrayLength() > 0);
            var text = q.GetProperty("text").GetString()!;
            var expected = exp.EnumerateArray().Select(e => e.GetString()!).ToHashSet(StringComparer.Ordinal);
            var sw = Stopwatch.StartNew();
            var result = await context.GetAsync(ws, new KnowledgeContextRequest(text, 4000, null, null, null, false), Ct);
            sw.Stop();
            latencies.Add(sw.Elapsed.TotalMilliseconds);
            Assert.Equal(ServiceOutcome.Ok, result.Outcome);

            var facts = result.Value!.Facts;
            tokens.Add(result.Value.EstimatedTokens);
            var firstHit = -1;
            for (var i = 0; i < facts.Count; i++)
            {
                var f = facts[i];
                if (expected.Any(e =>
                        f.Title.Contains(e, StringComparison.OrdinalIgnoreCase)
                        || f.Snippet.Contains(e, StringComparison.OrdinalIgnoreCase)))
                {
                    firstHit = i;
                    break;
                }
            }
            if (firstHit >= 0 && firstHit < 5)
            {
                hitsAt5++;
            }

            if (firstHit >= 0 && firstHit < 10)
            {
                hitsAt10++;
            }

            if (firstHit >= 0)
            {
                reciprocalSum += 1.0 / (firstHit + 1);
            }
        }

        var recall5 = hitsAt5 / (double)questions.Count;
        var recall10 = hitsAt10 / (double)questions.Count;
        var mrr = reciprocalSum / questions.Count;
        var meanTokens = tokens.Average();
        var meanLatency = latencies.Average();

        var output = TestContext.Current.TestOutputHelper;
        if (output is not null)
        {
            output.WriteLine(
                $"recall@5={recall5:F3} recall@10={recall10:F3} mrr={mrr:F3} meanTokens={meanTokens:F1} meanLatencyMs={meanLatency:F1}");
        }

        Assert.True(recall10 >= floor, $"recall@10 {recall10:F3} below floor {floor}");
    }
}

using System.Net;
using System.Text;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Knowledge.Embedding;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.UnitTests.Knowledge;

public sealed class TeiEmbeddingProviderTests
{
    private const string Prefix = "Represent this sentence for searching relevant passages: ";

    private static TeiEmbeddingProvider Create(StubHandler handler, ILogger<TeiEmbeddingProvider>? logger = null, int maxInputChars = 2000) =>
        new(
            new HttpClient(handler),
            Options.Create(new EmbeddingOptions
            {
                Provider = "tei",
                Tei = new TeiEmbeddingOptions { BaseUrl = "http://tei:8080/", Model = "BAAI/bge-small-en-v1.5", MaxInputChars = maxInputChars },
            }),
            logger ?? NullLogger<TeiEmbeddingProvider>.Instance);

    [Fact]
    public async Task EmbedQueryAsync_prepends_the_query_instruction()
    {
        var handler = StubHandler.Vectors(1);
        var provider = Create(handler);

        await provider.EmbedQueryAsync("how does auth work", CancellationToken.None);

        Assert.Equal([Prefix + "how does auth work"], handler.LastInputs);
    }

    [Fact]
    public async Task EmbedAsync_sends_chunk_text_without_a_prefix()
    {
        var handler = StubHandler.Vectors(1);
        var provider = Create(handler);

        await provider.EmbedAsync(["code"], CancellationToken.None);

        Assert.Equal(["code"], handler.LastInputs);
    }

    [Fact]
    public async Task Posts_to_the_embed_route()
    {
        var handler = StubHandler.Vectors(1);

        await Create(handler).EmbedAsync(["x"], CancellationToken.None);

        Assert.Equal("http://tei:8080/embed", handler.LastUri);
    }

    [Fact]
    public async Task Long_input_is_truncated_flagged_and_logged()
    {
        var handler = StubHandler.Vectors(2);
        var logger = new RecordingLogger();
        var provider = Create(handler, logger, maxInputChars: 1000);

        await provider.EmbedAsync([new string('a', 20_000), "short"], CancellationToken.None);

        Assert.All(handler.LastInputs, i => Assert.True(i.Length <= 1000));
        Assert.Equal("short", handler.LastInputs[1]);
        Assert.True(handler.LastTruncate);
        Assert.Contains(logger.Warnings, w => w.Contains("1 of 2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Returns_one_384_dimension_vector_for_one_input()
    {
        var vectors = await Create(StubHandler.Vectors(1)).EmbedAsync(["x"], CancellationToken.None);

        Assert.Single(vectors);
        Assert.Equal(384, vectors[0].Length);
    }

    [Fact]
    public async Task Vector_of_another_dimension_is_unavailable()
    {
        var handler = new StubHandler((_, _) => Json("[[0.1,0.2,0.3]]"));

        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() =>
            Create(handler).EmbedAsync(["x"], CancellationToken.None));
    }

    [Fact]
    public async Task Wrong_vector_count_is_unavailable()
    {
        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() =>
            Create(StubHandler.Vectors(1)).EmbedAsync(["a", "b"], CancellationToken.None));
    }

    [Fact]
    public async Task Bad_json_is_unavailable()
    {
        var handler = new StubHandler((_, _) => Json("not json"));

        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() =>
            Create(handler).EmbedAsync(["x"], CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge)]
    public async Task Non_success_status_is_unavailable(HttpStatusCode status)
    {
        var handler = new StubHandler((_, _) => new HttpResponseMessage(status));

        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() =>
            Create(handler).EmbedAsync(["x"], CancellationToken.None));
    }

    [Fact]
    public async Task Connection_failure_is_unavailable()
    {
        var handler = new StubHandler((_, _) => throw new HttpRequestException("refused"));

        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() =>
            Create(handler).EmbedQueryAsync("q", CancellationToken.None));
    }

    [Fact]
    public async Task Timeout_is_unavailable()
    {
        var handler = new StubHandler((_, _) => throw new TaskCanceledException("timed out"));

        await Assert.ThrowsAsync<EmbeddingUnavailableException>(() =>
            Create(handler).EmbedAsync(["x"], CancellationToken.None));
    }

    [Fact]
    public async Task Caller_cancellation_propagates()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var handler = new StubHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Json("[]");
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Create(handler).EmbedAsync(["x"], cts.Token));
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public string[] LastInputs { get; private set; } = [];
        public bool LastTruncate { get; private set; }
        public string? LastUri { get; private set; }

        public static StubHandler Vectors(int count) =>
            new((_, _) => Json("[" + string.Join(',', Enumerable.Range(0, count).Select(_ => "[" + string.Join(',', Enumerable.Repeat("0.01", 384)) + "]")) + "]"));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastUri = request.RequestUri?.ToString();
            if (request.Content is not null)
            {
                using var doc = JsonDocument.Parse(await request.Content.ReadAsStringAsync(cancellationToken));
                LastInputs = doc.RootElement.GetProperty("inputs").EnumerateArray().Select(e => e.GetString()!).ToArray();
                LastTruncate = doc.RootElement.GetProperty("truncate").GetBoolean();
            }

            return respond(request, cancellationToken);
        }
    }

    private sealed class RecordingLogger : ILogger<TeiEmbeddingProvider>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}

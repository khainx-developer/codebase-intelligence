using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.UnitTests.TypeScript;

public sealed class TypeScriptSampleFixture
{
    public const string CommitSha1 = "0123456789abcdef0123456789abcdef01234567";
    public const string CommitSha2 = "abcdef0123456789abcdef0123456789abcdef01";

    public static readonly RepositoryId RepositoryA = new(Guid.Parse("0196f1a2-0000-7000-8000-000000000003"));
    public static readonly RepositoryId RepositoryB = new(Guid.Parse("0196f1a2-0000-7000-8000-000000000004"));

    private readonly Lazy<Task<CodeExtractionResult>> _repositoryACommit1 = new(() => AnalyzeAsync(RepositoryA, CommitSha1));
    private readonly Lazy<Task<CodeExtractionResult>> _repositoryACommit2 = new(() => AnalyzeAsync(RepositoryA, CommitSha2));
    private readonly Lazy<Task<CodeExtractionResult>> _repositoryBCommit1 = new(() => AnalyzeAsync(RepositoryB, CommitSha1));
    private readonly Lazy<Task<CodeExtractionResult>> _secondRunRepositoryACommit1 = new(() => AnalyzeAsync(RepositoryA, CommitSha1));

    public Task<CodeExtractionResult> RepositoryACommit1 => _repositoryACommit1.Value;

    public Task<CodeExtractionResult> RepositoryACommit1SecondRun => _secondRunRepositoryACommit1.Value;

    public Task<CodeExtractionResult> RepositoryACommit2 => _repositoryACommit2.Value;

    public Task<CodeExtractionResult> RepositoryBCommit1 => _repositoryBCommit1.Value;

    private static Task<CodeExtractionResult> AnalyzeAsync(RepositoryId repositoryId, string commitSha)
    {
        var analyzer = TypeScriptTestHost.CreateAnalyzer();
        return analyzer.AnalyzeAsync(new CodeAnalysisRequest(repositoryId, TypeScriptTestHost.SampleRoot(), commitSha), CancellationToken.None);
    }
}

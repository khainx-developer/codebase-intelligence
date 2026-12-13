using CodebaseIntelligence.Analysis.Abstractions;
using CodebaseIntelligence.Analysis.DotNet;
using CodebaseIntelligence.Domain.Common;
using Microsoft.Extensions.Logging.Abstractions;

namespace CodebaseIntelligence.UnitTests.DotNet;

public sealed class SampleAnalysisFixture
{
    public const string CommitSha1 = "0123456789abcdef0123456789abcdef01234567";
    public const string CommitSha2 = "abcdef0123456789abcdef0123456789abcdef01";

    public static readonly RepositoryId RepositoryA = new(Guid.Parse("0196f1a2-0000-7000-8000-000000000001"));
    public static readonly RepositoryId RepositoryB = new(Guid.Parse("0196f1a2-0000-7000-8000-000000000002"));

    private readonly Lazy<Task<CodeExtractionResult>> _repositoryACommit1 = new(() => AnalyzeAsync(RepositoryA, CommitSha1));
    private readonly Lazy<Task<CodeExtractionResult>> _repositoryACommit2 = new(() => AnalyzeAsync(RepositoryA, CommitSha2));
    private readonly Lazy<Task<CodeExtractionResult>> _repositoryBCommit1 = new(() => AnalyzeAsync(RepositoryB, CommitSha1));
    private readonly Lazy<Task<CodeExtractionResult>> _secondRunRepositoryACommit1 = new(() => AnalyzeAsync(RepositoryA, CommitSha1));

    public Task<CodeExtractionResult> RepositoryACommit1 => _repositoryACommit1.Value;

    public Task<CodeExtractionResult> RepositoryACommit1SecondRun => _secondRunRepositoryACommit1.Value;

    public Task<CodeExtractionResult> RepositoryACommit2 => _repositoryACommit2.Value;

    public Task<CodeExtractionResult> RepositoryBCommit1 => _repositoryBCommit1.Value;

    public static string SampleRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "CodebaseIntelligence.slnx")))
        {
            directory = directory.Parent;
        }

        return directory is null
            ? throw new InvalidOperationException("The repository root was not found above the test binaries.")
            : Path.Combine(directory.FullName, "tests", "CodebaseIntelligence.UnitTests", "Fixtures", "DotNet", "Sample");
    }

    private static Task<CodeExtractionResult> AnalyzeAsync(RepositoryId repositoryId, string commitSha) =>
        new DotNetCodeAnalyzer(NullLogger<DotNetCodeAnalyzer>.Instance, TimeProvider.System)
            .AnalyzeAsync(new CodeAnalysisRequest(repositoryId, SampleRoot(), commitSha), CancellationToken.None);
}

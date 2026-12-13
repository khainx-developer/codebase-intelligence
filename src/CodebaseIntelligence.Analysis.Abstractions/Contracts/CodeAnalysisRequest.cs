using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Analysis.Abstractions;

/// <summary>A checked-out source tree at one commit. The analyzer never reads Git itself.</summary>
/// <param name="RootPath">Absolute path of the repository root on disk.</param>
/// <param name="CommitSha">The commit the checkout represents; stamped on every evidence reference.</param>
public sealed record CodeAnalysisRequest(RepositoryId RepositoryId, string RootPath, string CommitSha);

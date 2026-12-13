using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Analysis.Abstractions;

/// <summary>Commit-scoped pointer to the source behind an extracted fact. Lines are 1-based and inclusive.</summary>
public sealed record SourceReference(RepositoryId RepositoryId, string CommitSha, string Path, int StartLine, int EndLine);

namespace CodebaseIntelligence.Domain.Common;

/// <summary>Commit-scoped pointer to the source that supports a piece of knowledge.</summary>
public sealed record SourceEvidence(FileId? FileId, string CommitSha, int StartLine, int EndLine);

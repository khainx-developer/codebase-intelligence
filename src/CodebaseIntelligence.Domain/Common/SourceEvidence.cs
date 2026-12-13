namespace CodebaseIntelligence.Domain.Common;

/// <summary>Commit-scoped pointer to the source that supports a piece of knowledge.</summary>
/// <param name="FileId">The <c>files.Id</c> of the version span in force at the evidence commit.</param>
public sealed record SourceEvidence(FileId? FileId, string CommitSha, int StartLine, int EndLine);

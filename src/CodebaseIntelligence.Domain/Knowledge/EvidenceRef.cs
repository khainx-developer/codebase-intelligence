using CodebaseIntelligence.Domain.Common;

namespace CodebaseIntelligence.Domain.Knowledge;

public sealed record EvidenceRef(RepositoryId Repository, string CommitSha, string Path, int StartLine, int EndLine);

using CodebaseIntelligence.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CodebaseIntelligence.Infrastructure.Persistence;

// Explicit converters (not generic): EF compiles them into expression trees, which can't call static abstract members.
internal sealed class WorkspaceIdConverter() : ValueConverter<WorkspaceId, Guid>(v => v.Value, v => new WorkspaceId(v));
internal sealed class RepositoryIdConverter() : ValueConverter<RepositoryId, Guid>(v => v.Value, v => new RepositoryId(v));
internal sealed class KnowledgeVersionIdConverter() : ValueConverter<KnowledgeVersionId, Guid>(v => v.Value, v => new KnowledgeVersionId(v));
internal sealed class IngestionJobIdConverter() : ValueConverter<IngestionJobId, Guid>(v => v.Value, v => new IngestionJobId(v));
internal sealed class FileIdConverter() : ValueConverter<FileId, Guid>(v => v.Value, v => new FileId(v));
internal sealed class SymbolIdConverter() : ValueConverter<SymbolId, Guid>(v => v.Value, v => new SymbolId(v));
internal sealed class RelationshipIdConverter() : ValueConverter<RelationshipId, Guid>(v => v.Value, v => new RelationshipId(v));
internal sealed class ApiKeyIdConverter() : ValueConverter<ApiKeyId, Guid>(v => v.Value, v => new ApiKeyId(v));
internal sealed class ToolCallAuditIdConverter() : ValueConverter<ToolCallAuditId, Guid>(v => v.Value, v => new ToolCallAuditId(v));
internal sealed class ChunkIdConverter() : ValueConverter<ChunkId, Guid>(v => v.Value, v => new ChunkId(v));
internal sealed class InterpretationIdConverter() : ValueConverter<InterpretationId, Guid>(v => v.Value, v => new InterpretationId(v));
internal sealed class IssueIdConverter() : ValueConverter<IssueId, Guid>(v => v.Value, v => new IssueId(v));
internal sealed class JiraSourceIdConverter() : ValueConverter<JiraSourceId, Guid>(v => v.Value, v => new JiraSourceId(v));
internal sealed class AcceptanceCriterionIdConverter() : ValueConverter<AcceptanceCriterionId, Guid>(v => v.Value, v => new AcceptanceCriterionId(v));
internal sealed class IssueCommentIdConverter() : ValueConverter<IssueCommentId, Guid>(v => v.Value, v => new IssueCommentId(v));
internal sealed class DocumentIdConverter() : ValueConverter<DocumentId, Guid>(v => v.Value, v => new DocumentId(v));
internal sealed class SectionIdConverter() : ValueConverter<SectionId, Guid>(v => v.Value, v => new SectionId(v));
internal sealed class GitCommitIdConverter() : ValueConverter<GitCommitId, Guid>(v => v.Value, v => new GitCommitId(v));
internal sealed class PullRequestIdConverter() : ValueConverter<PullRequestId, Guid>(v => v.Value, v => new PullRequestId(v));
internal sealed class GitHubSourceIdConverter() : ValueConverter<GitHubSourceId, Guid>(v => v.Value, v => new GitHubSourceId(v));

internal static class ConventionExtensions
{
    public static void ConfigureKnowledgeConventions(this ModelConfigurationBuilder b)
    {
        b.Properties<WorkspaceId>().HaveConversion<WorkspaceIdConverter>();
        b.Properties<RepositoryId>().HaveConversion<RepositoryIdConverter>();
        b.Properties<KnowledgeVersionId>().HaveConversion<KnowledgeVersionIdConverter>();
        b.Properties<IngestionJobId>().HaveConversion<IngestionJobIdConverter>();
        b.Properties<FileId>().HaveConversion<FileIdConverter>();
        b.Properties<SymbolId>().HaveConversion<SymbolIdConverter>();
        b.Properties<RelationshipId>().HaveConversion<RelationshipIdConverter>();
        b.Properties<ApiKeyId>().HaveConversion<ApiKeyIdConverter>();
        b.Properties<ToolCallAuditId>().HaveConversion<ToolCallAuditIdConverter>();

        // Enums are stored as text so rows stay readable and enum reordering can't corrupt data.
        b.Properties<EntityKind>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<SourceLanguage>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<SymbolKind>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<RelationshipType>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<Origin>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<Confidence>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<KnowledgeVersionStatus>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<IngestionJobType>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<IngestionJobStatus>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<IngestionPhase>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<ToolCallOutcome>().HaveConversion<string>().HaveMaxLength(16);
        b.Properties<ChunkKind>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<InterpretationStatus>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<InterpretationSubjectKind>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<LinkReviewStatus>().HaveConversion<string>().HaveMaxLength(32);
        b.Properties<ChunkId>().HaveConversion<ChunkIdConverter>();
        b.Properties<InterpretationId>().HaveConversion<InterpretationIdConverter>();
        b.Properties<IssueId>().HaveConversion<IssueIdConverter>();
        b.Properties<JiraSourceId>().HaveConversion<JiraSourceIdConverter>();
        b.Properties<AcceptanceCriterionId>().HaveConversion<AcceptanceCriterionIdConverter>();
        b.Properties<IssueCommentId>().HaveConversion<IssueCommentIdConverter>();
        b.Properties<DocumentId>().HaveConversion<DocumentIdConverter>();
        b.Properties<SectionId>().HaveConversion<SectionIdConverter>();
        b.Properties<GitCommitId>().HaveConversion<GitCommitIdConverter>();
        b.Properties<PullRequestId>().HaveConversion<PullRequestIdConverter>();
        b.Properties<GitHubSourceId>().HaveConversion<GitHubSourceIdConverter>();
        b.Properties<GitFileChangeType>().HaveConversion<string>().HaveMaxLength(32);
    }
}

using System.Text.Json;
using CodebaseIntelligence.Domain.Access;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class WorkspaceConfiguration : IEntityTypeConfiguration<Workspace>
{
    public void Configure(EntityTypeBuilder<Workspace> b)
    {
        b.ToTable("workspaces");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).IsRequired().HasMaxLength(200);
        b.HasIndex(x => x.Name).IsUnique();
    }
}

internal sealed class RepositoryConfiguration : IEntityTypeConfiguration<Repository>
{
    public void Configure(EntityTypeBuilder<Repository> b)
    {
        b.ToTable("repositories");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).IsRequired().HasMaxLength(200);
        b.Property(x => x.Location).IsRequired();
        b.Property(x => x.DefaultBranch).IsRequired().HasMaxLength(200);
        b.Property(x => x.LastIndexedCommit).HasMaxLength(64);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.WorkspaceId, x.Name }).IsUnique();
    }
}

internal sealed class KnowledgeVersionConfiguration : IEntityTypeConfiguration<KnowledgeVersion>
{
    public void Configure(EntityTypeBuilder<KnowledgeVersion> b)
    {
        b.ToTable("knowledge_versions");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.CommitSha).IsRequired().HasMaxLength(64);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.RepositoryId, x.Number }).IsUnique();
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId, x.Status });
    }
}

internal sealed class SourceFileConfiguration : IEntityTypeConfiguration<SourceFile>
{
    public void Configure(EntityTypeBuilder<SourceFile> b)
    {
        b.ToTable("files");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Path).IsRequired();
        b.Property(x => x.ContentHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.ArtifactSha256).HasMaxLength(64);
        b.Property(x => x.CommitSha).IsRequired().HasMaxLength(64);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.RepositoryId, x.Path }, "UX_files_RepositoryId_Path_current")
            .IsUnique()
            .HasFilter("\"ValidToVersion\" IS NULL");
        b.HasIndex(x => new { x.RepositoryId, x.Path }, "IX_files_RepositoryId_Path_history");
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId, x.ValidToVersion });

        // 'simple' config: paths and identifiers must not be stemmed or stop-worded.
        b.Property<NpgsqlTypes.NpgsqlTsVector>("SearchVector")
            .HasComputedColumnSql($"to_tsvector('simple', {SearchText.Tokens("\"Path\"")})", stored: true);
        b.HasIndex("SearchVector").HasMethod("GIN");
    }
}

internal sealed class SymbolConfiguration : IEntityTypeConfiguration<Symbol>
{
    public void Configure(EntityTypeBuilder<Symbol> b)
    {
        b.ToTable("symbols");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Key).IsRequired();
        b.Property(x => x.Name).IsRequired();
        b.Property(x => x.QualifiedName).IsRequired();
        b.Property(x => x.Accessibility).HasMaxLength(32);
        b.Property(x => x.ExtractionMethod).IsRequired().HasMaxLength(64);
        b.Property(x => x.AnalyzerVersion).IsRequired().HasMaxLength(64);
        b.ComplexProperty(x => x.Evidence, e =>
        {
            e.Property(p => p.CommitSha).IsRequired().HasMaxLength(64);
        });
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<SourceFile>().WithMany().HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Cascade);

        b.HasIndex(x => new { x.WorkspaceId, x.QualifiedName });
        b.HasIndex(x => new { x.WorkspaceId, x.Name });
        b.HasIndex(x => x.FileId);
        b.HasIndex(x => x.ParentId);

        b.Property<NpgsqlTypes.NpgsqlTsVector>("SearchVector")
            .HasComputedColumnSql(
                $"setweight(to_tsvector('simple', {SearchText.Tokens("\"Name\"")}), 'A') || setweight(to_tsvector('simple', {SearchText.Tokens("\"QualifiedName\"")}), 'B') || setweight(to_tsvector('simple', {SearchText.Tokens("\"Signature\"")}), 'C')",
                stored: true);
        b.HasIndex("SearchVector").HasMethod("GIN");
    }
}

internal sealed class ToolCallAuditConfiguration : IEntityTypeConfiguration<ToolCallAudit>
{
    public void Configure(EntityTypeBuilder<ToolCallAudit> b)
    {
        b.ToTable("tool_call_audit");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ToolName).IsRequired().HasMaxLength(64);
        b.Property(x => x.ArgumentsJson).IsRequired().HasMaxLength(2048);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.WorkspaceId, x.OccurredAt });
        b.HasIndex(x => x.ApiKeyId);
    }
}

internal sealed class ApiKeyConfiguration : IEntityTypeConfiguration<ApiKey>
{
    public void Configure(EntityTypeBuilder<ApiKey> b)
    {
        b.ToTable("api_keys");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Name).IsRequired().HasMaxLength(200);
        b.Property(x => x.Prefix).IsRequired().HasMaxLength(8);
        b.Property(x => x.KeyHash).IsRequired().HasMaxLength(32);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.Prefix).IsUnique();
        b.HasIndex(x => x.WorkspaceId);
    }
}

internal sealed class RelationshipConfiguration : IEntityTypeConfiguration<Relationship>
{
    public void Configure(EntityTypeBuilder<Relationship> b)
    {
        b.ToTable("relationships");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.ExtractionMethod).IsRequired().HasMaxLength(64);
        b.Property(x => x.AnalyzerVersion).IsRequired().HasMaxLength(64);
        b.ComplexProperty(x => x.Evidence, e =>
        {
            e.Property(p => p.CommitSha).IsRequired().HasMaxLength(64);
        });

        // Only explicit-link rows carry this; the check constraint below makes it mandatory for them.
        b.ComplexProperty(x => x.LinkEvidence, e => e.ToJson());

        // Source/target are polymorphic (EntityKind + id), so there is intentionally no FK on them.
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);

        b.ToTable(t => t.HasCheckConstraint(
            "ck_relationships_target",
            "(\"TargetId\" IS NOT NULL AND \"TargetKind\" IS NOT NULL) <> (\"TargetExternalKey\" IS NOT NULL)"));
        b.ToTable(t => t.HasCheckConstraint(
            "ck_relationships_link_evidence",
            "\"Origin\" <> 'SourceLink' OR \"LinkEvidence\" IS NOT NULL"));
        b.ToTable(t => t.HasCheckConstraint(
            "ck_relationships_candidate",
            "\"Origin\" <> 'Candidate' OR (\"LinkEvidence\" IS NOT NULL AND \"CandidateConfidence\" IS NOT NULL AND \"CandidateConfidence\" <> 'High' AND \"CandidateStatus\" IS NOT NULL)"));

        b.HasIndex(x => new { x.WorkspaceId, x.SourceId, x.Type });
        b.HasIndex(x => new { x.WorkspaceId, x.TargetId, x.Type });
        b.HasIndex(x => new { x.WorkspaceId, x.TargetExternalKey });
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId });
    }
}

internal sealed class IngestionJobConfiguration : IEntityTypeConfiguration<IngestionJob>
{
    public void Configure(EntityTypeBuilder<IngestionJob> b)
    {
        b.ToTable("ingestion_jobs");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Type).HasConversion<string>().HasMaxLength(32);
        b.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        b.Property(x => x.TargetCommitSha).IsRequired().HasMaxLength(64);
        b.Property(x => x.BaseCommitSha).HasMaxLength(64);
        b.Property(x => x.Checkpoint);
        b.Property(x => x.Phase).HasDefaultValue(IngestionPhase.None);
        b.Property(x => x.UpdatedAt);
        b.Property(x => x.NextAttemptAt);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId, x.Status });
        b.HasIndex(x => x.RepositoryId)
            .IsUnique()
            .HasFilter("\"Status\" IN ('Queued','Running')")
            .HasDatabaseName("UX_ingestion_jobs_RepositoryId_active");
    }
}


/// <summary>
/// SQL for tokenizing identifiers and paths. Postgres' default parser keeps "A.B" and "src/x/Y.cs" as single tokens,
/// so we emit (1) the pieces split on punctuation and (2) the pieces further split on camelCase boundaries.
/// Only immutable functions are used because the result feeds a stored generated column.
/// </summary>
internal static class SearchText
{
    public static string Tokens(string column) =>
        $"""
        regexp_replace(coalesce({column}, ''), '[^A-Za-z0-9]+', ' ', 'g') || ' ' || regexp_replace(regexp_replace(coalesce({column}, ''), '([a-z0-9])([A-Z])', '\1 \2', 'g'), '[^A-Za-z0-9]+', ' ', 'g')
        """;
}

internal sealed class SourceChunkConfiguration : IEntityTypeConfiguration<SourceChunk>
{
    public void Configure(EntityTypeBuilder<SourceChunk> b)
    {
        b.ToTable("source_chunks");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Path).IsRequired();
        b.Property(x => x.Language).HasMaxLength(32);
        b.Property(x => x.HeadingPath);
        b.Property(x => x.CommitSha).IsRequired().HasMaxLength(64);
        b.Property(x => x.Text).IsRequired();
        b.Property(x => x.ContentHash).IsRequired().HasMaxLength(64);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId, x.ValidFromVersion });
        b.HasIndex(x => new { x.RepositoryId, x.LastSeenVersion });
        b.HasIndex(x => x.SymbolId);

        b.Property<NpgsqlTypes.NpgsqlTsVector>("SearchVector")
            .HasComputedColumnSql($"to_tsvector('simple', {SearchText.Tokens("\"Text\"")})", stored: true);
        b.HasIndex("SearchVector").HasMethod("GIN");
    }
}

internal sealed class ChunkEmbeddingConfiguration : IEntityTypeConfiguration<ChunkEmbedding>
{
    public void Configure(EntityTypeBuilder<ChunkEmbedding> b)
    {
        b.ToTable("chunk_embeddings");
        b.HasKey(x => x.ChunkId);
        b.Property(x => x.ChunkId).ValueGeneratedNever();
        b.Property(x => x.ContentHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.Model).IsRequired().HasMaxLength(64);
        b.Property(x => x.Embedding).HasColumnType("vector(384)");
        b.HasOne<SourceChunk>().WithMany().HasForeignKey(x => x.ChunkId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId, x.Model });
        b.HasIndex(x => x.Embedding).HasMethod("hnsw").HasOperators("vector_cosine_ops");
    }
}

internal sealed class AiInterpretationConfiguration : IEntityTypeConfiguration<AiInterpretation>
{
    public void Configure(EntityTypeBuilder<AiInterpretation> b)
    {
        b.ToTable("ai_interpretations");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Model).IsRequired().HasMaxLength(64);
        b.Property(x => x.PromptId).IsRequired().HasMaxLength(64);
        b.Property(x => x.PromptVersion).IsRequired().HasMaxLength(16);
        b.Property(x => x.InputHash).IsRequired().HasMaxLength(64);
        b.Property(x => x.Summary).IsRequired();
        b.Property(x => x.DetailsJson).IsRequired();
        b.Property(x => x.CommitSha).IsRequired().HasMaxLength(64);
        b.Property(x => x.ReviewedBy).HasMaxLength(200);
        b.Property(x => x.Evidence)
            .HasColumnType("jsonb")
            .HasConversion(
                new ValueConverter<IReadOnlyList<EvidenceRef>, string>(
                    v => JsonSerializer.Serialize(v),
                    v => JsonSerializer.Deserialize<IReadOnlyList<EvidenceRef>>(v) ?? Array.Empty<EvidenceRef>()));
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.ToTable(t => t.HasCheckConstraint("ck_ai_interpretations_origin", "\"Origin\" = 'AiInferred'"));
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId, x.SubjectKind, x.Status });
        b.HasIndex(x => new { x.Id, x.PromptId, x.PromptVersion, x.InputHash })
            .IsUnique()
            .AreNullsDistinct(false);
    }
}

internal sealed class IssueConfiguration : IEntityTypeConfiguration<Issue>
{
    public void Configure(EntityTypeBuilder<Issue> b)
    {
        b.ToTable("issues");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Key).IsRequired().HasMaxLength(64);
        b.Property(x => x.ProjectKey).IsRequired().HasMaxLength(64);
        b.Property(x => x.IssueType).IsRequired().HasMaxLength(64);
        b.Property(x => x.Status).IsRequired().HasMaxLength(128);
        b.Property(x => x.Summary).IsRequired();
        b.Property(x => x.Description).IsRequired();
        b.Property(x => x.SourceUrl).IsRequired();
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.WorkspaceId, x.Key }).IsUnique();
        b.HasIndex(x => new { x.WorkspaceId, x.ProjectKey });
    }
}

internal sealed class AcceptanceCriterionConfiguration : IEntityTypeConfiguration<AcceptanceCriterion>
{
    public void Configure(EntityTypeBuilder<AcceptanceCriterion> b)
    {
        b.ToTable("acceptance_criteria");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Text).IsRequired();
        b.Property(x => x.Key).IsRequired().HasMaxLength(64);
        b.Property(x => x.SourceUrl).IsRequired();
        b.HasOne<Issue>().WithMany().HasForeignKey(x => x.IssueId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.IssueId, x.Ordinal }).IsUnique();
        b.HasIndex(x => x.WorkspaceId);
    }
}

internal sealed class IssueCommentConfiguration : IEntityTypeConfiguration<IssueComment>
{
    public void Configure(EntityTypeBuilder<IssueComment> b)
    {
        b.ToTable("issue_comments");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.JiraCommentId).IsRequired().HasMaxLength(64);
        b.Property(x => x.Author).IsRequired().HasMaxLength(200);
        b.Property(x => x.Body).IsRequired();
        b.HasOne<Issue>().WithMany().HasForeignKey(x => x.IssueId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.IssueId, x.JiraCommentId }).IsUnique();
        b.HasIndex(x => x.WorkspaceId);
    }
}

internal sealed class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> b)
    {
        b.ToTable("documents");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.SourcePath).IsRequired();
        b.Property(x => x.ContentHash).IsRequired().HasMaxLength(64);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId, x.SourcePath }).IsUnique();
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId, x.IsActive });
    }
}

internal sealed class SectionConfiguration : IEntityTypeConfiguration<Section>
{
    public void Configure(EntityTypeBuilder<Section> b)
    {
        b.ToTable("sections");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Title).IsRequired();
        b.Property(x => x.Text).IsRequired();
        b.Property(x => x.SourcePath).IsRequired();
        b.Property(x => x.ContentHash).IsRequired().HasMaxLength(64);
        b.HasOne<Document>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.DocumentId, x.Ordinal }).IsUnique();
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId });
    }
}

internal sealed class JiraSyncCheckpointConfiguration : IEntityTypeConfiguration<JiraSyncCheckpoint>
{
    public void Configure(EntityTypeBuilder<JiraSyncCheckpoint> b)
    {
        b.ToTable("jira_sync_checkpoints");
        b.HasKey(x => new { x.WorkspaceId, x.ProjectKey });
        b.Property(x => x.ProjectKey).HasMaxLength(64);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
    }
}

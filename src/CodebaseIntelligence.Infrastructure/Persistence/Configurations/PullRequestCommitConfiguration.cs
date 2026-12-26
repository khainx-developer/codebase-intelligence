using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class PullRequestCommitConfiguration : IEntityTypeConfiguration<PullRequestCommit>
{
    public void Configure(EntityTypeBuilder<PullRequestCommit> b)
    {
        b.ToTable("pull_request_commits");
        b.HasKey(x => new { x.PullRequestId, x.Sha });
        b.Property(x => x.Sha).HasMaxLength(64);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<PullRequest>().WithMany().HasForeignKey(x => x.PullRequestId).OnDelete(DeleteBehavior.Cascade);
        // The commit row may be created later or never (ADR 0037), so the link survives its removal.
        b.HasOne<GitCommit>().WithMany().HasForeignKey(x => x.GitCommitId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.RepositoryId, x.Sha });
        b.HasIndex(x => x.WorkspaceId);
    }
}

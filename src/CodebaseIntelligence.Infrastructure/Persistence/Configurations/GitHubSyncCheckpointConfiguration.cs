using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class GitHubSyncCheckpointConfiguration : IEntityTypeConfiguration<GitHubSyncCheckpoint>
{
    public void Configure(EntityTypeBuilder<GitHubSyncCheckpoint> b)
    {
        b.ToTable("github_sync_checkpoints");
        b.HasKey(x => new { x.WorkspaceId, x.RepositoryId });
        b.Property(x => x.UpdatedAtCursor).HasColumnType("timestamp with time zone");
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
    }
}

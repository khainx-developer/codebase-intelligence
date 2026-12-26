using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class GitChangeCheckpointConfiguration : IEntityTypeConfiguration<GitChangeCheckpoint>
{
    public void Configure(EntityTypeBuilder<GitChangeCheckpoint> b)
    {
        b.ToTable("git_change_checkpoints");
        b.HasKey(x => new { x.WorkspaceId, x.RepositoryId });
        b.Property(x => x.LastProcessedSha).IsRequired().HasMaxLength(64);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
    }
}

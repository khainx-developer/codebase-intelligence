using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class PullRequestConfiguration : IEntityTypeConfiguration<PullRequest>
{
    public void Configure(EntityTypeBuilder<PullRequest> b)
    {
        b.ToTable("pull_requests");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Title).IsRequired();
        b.Property(x => x.Body).IsRequired();
        b.Property(x => x.State).IsRequired().HasMaxLength(32);
        b.Property(x => x.Author).IsRequired().HasMaxLength(200);
        b.Property(x => x.BaseRef).IsRequired().HasMaxLength(255);
        b.Property(x => x.HeadRef).IsRequired().HasMaxLength(255);
        b.Property(x => x.HeadSha).IsRequired().HasMaxLength(64);
        b.Property(x => x.HtmlUrl).IsRequired().HasMaxLength(2048);
        b.Property(x => x.Reference).IsRequired().HasMaxLength(32);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.RepositoryId, x.Number }).IsUnique();
        b.HasIndex(x => x.WorkspaceId);
    }
}

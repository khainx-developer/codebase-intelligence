using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class GitHubSourceConfiguration : IEntityTypeConfiguration<GitHubSource>
{
    public void Configure(EntityTypeBuilder<GitHubSource> b)
    {
        b.ToTable("github_sources");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Owner).IsRequired().HasMaxLength(100);
        b.Property(x => x.Name).IsRequired().HasMaxLength(100);
        b.Ignore(x => x.SecretName);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId }).IsUnique();
    }
}

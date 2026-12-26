using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class GitCommitFileChangeConfiguration : IEntityTypeConfiguration<GitCommitFileChange>
{
    public void Configure(EntityTypeBuilder<GitCommitFileChange> b)
    {
        b.ToTable("git_commit_file_changes");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Path).IsRequired();
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<GitCommit>().WithMany().HasForeignKey(x => x.CommitId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.CommitId, x.Path }).IsUnique();
        b.HasIndex(x => new { x.WorkspaceId, x.RepositoryId });
    }
}

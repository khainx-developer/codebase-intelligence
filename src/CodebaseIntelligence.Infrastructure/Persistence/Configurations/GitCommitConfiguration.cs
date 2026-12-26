using System.Text.Json;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class GitCommitConfiguration : IEntityTypeConfiguration<GitCommit>
{
    public void Configure(EntityTypeBuilder<GitCommit> b)
    {
        b.ToTable("git_commits");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Sha).IsRequired().HasMaxLength(64);
        b.Property(x => x.AuthorName).IsRequired().HasMaxLength(200);
        b.Property(x => x.AuthorEmail).IsRequired().HasMaxLength(320);
        b.Property(x => x.Subject).IsRequired().HasMaxLength(500);
        b.Property(x => x.ParentShas)
            .HasColumnType("jsonb")
            .HasConversion(
                new ValueConverter<IReadOnlyList<string>, string>(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<string[]>(v, (JsonSerializerOptions?)null) ?? Array.Empty<string>()));
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<Repository>().WithMany().HasForeignKey(x => x.RepositoryId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.RepositoryId, x.Sha }).IsUnique();
        b.HasIndex(x => x.WorkspaceId);
    }
}

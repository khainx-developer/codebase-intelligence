using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CodebaseIntelligence.Infrastructure.Persistence.Configurations;

internal sealed class JiraSourceConfiguration : IEntityTypeConfiguration<JiraSource>
{
    public void Configure(EntityTypeBuilder<JiraSource> b)
    {
        b.ToTable("jira_sources");
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.SiteUrl).IsRequired().HasMaxLength(2048);
        b.Property(x => x.Email).IsRequired().HasMaxLength(254);
        b.Property(x => x.ProjectKey).IsRequired().HasMaxLength(32);
        b.Property(x => x.AcceptanceCriteriaFieldId).IsRequired().HasMaxLength(64);
        b.Ignore(x => x.SecretName);
        b.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId).OnDelete(DeleteBehavior.Cascade);

        // One source per project in a workspace (ADR 0035): issue ids and checkpoints are keyed by project key.
        b.HasIndex(x => new { x.WorkspaceId, x.ProjectKey }).IsUnique();
    }
}

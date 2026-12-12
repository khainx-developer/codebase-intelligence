using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;

namespace CodebaseIntelligence.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<Repository> Repositories => Set<Repository>();
    public DbSet<KnowledgeVersion> KnowledgeVersions => Set<KnowledgeVersion>();
    public DbSet<SourceFile> Files => Set<SourceFile>();
    public DbSet<Symbol> Symbols => Set<Symbol>();
    public DbSet<Relationship> Relationships => Set<Relationship>();
    public DbSet<IngestionJob> IngestionJobs => Set<IngestionJob>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ConfigureKnowledgeConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
}

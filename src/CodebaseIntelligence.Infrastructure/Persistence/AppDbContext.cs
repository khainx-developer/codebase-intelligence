using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Domain.Access;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Domain.Knowledge;
using Microsoft.EntityFrameworkCore;
using SourceChunkEntity = CodebaseIntelligence.Domain.Knowledge.SourceChunk;

namespace CodebaseIntelligence.Infrastructure.Persistence;

public sealed class AppDbContext(
    DbContextOptions<AppDbContext> options,
    ICurrentWorkspace? currentWorkspace = null) : DbContext(options)
{
    private readonly ICurrentWorkspace? _currentWorkspace = currentWorkspace;

    internal WorkspaceId? ScopedWorkspaceId => _currentWorkspace?.WorkspaceId;

    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<Repository> Repositories => Set<Repository>();
    public DbSet<KnowledgeVersion> KnowledgeVersions => Set<KnowledgeVersion>();
    public DbSet<SourceFile> Files => Set<SourceFile>();
    public DbSet<Symbol> Symbols => Set<Symbol>();
    public DbSet<Relationship> Relationships => Set<Relationship>();
    public DbSet<IngestionJob> IngestionJobs => Set<IngestionJob>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<ToolCallAudit> ToolCallAudits => Set<ToolCallAudit>();
    public DbSet<SourceChunkEntity> SourceChunks => Set<SourceChunkEntity>();
    public DbSet<ChunkEmbedding> ChunkEmbeddings => Set<ChunkEmbedding>();
    public DbSet<AiInterpretation> AiInterpretations => Set<AiInterpretation>();
    public DbSet<Issue> Issues => Set<Issue>();
    public DbSet<AcceptanceCriterion> AcceptanceCriteria => Set<AcceptanceCriterion>();
    public DbSet<IssueComment> IssueComments => Set<IssueComment>();
    public DbSet<JiraSyncCheckpoint> JiraSyncCheckpoints => Set<JiraSyncCheckpoint>();
    public DbSet<JiraSource> JiraSources => Set<JiraSource>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<GitCommit> GitCommits => Set<GitCommit>();
    public DbSet<GitCommitFileChange> GitCommitFileChanges => Set<GitCommitFileChange>();
    public DbSet<GitChangeCheckpoint> GitChangeCheckpoints => Set<GitChangeCheckpoint>();
    public DbSet<PullRequest> PullRequests => Set<PullRequest>();
    public DbSet<PullRequestCommit> PullRequestCommits => Set<PullRequestCommit>();
    public DbSet<GitHubSource> GitHubSources => Set<GitHubSource>();
    public DbSet<GitHubSyncCheckpoint> GitHubSyncCheckpoints => Set<GitHubSyncCheckpoint>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.ConfigureKnowledgeConventions();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("vector");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);
        ApplyWorkspaceQueryFilters(modelBuilder);
    }

    private void ApplyWorkspaceQueryFilters(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Repository>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<KnowledgeVersion>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<SourceFile>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<Symbol>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<Relationship>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<IngestionJob>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<ToolCallAudit>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<SourceChunkEntity>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<AiInterpretation>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<Issue>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<AcceptanceCriterion>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<IssueComment>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<JiraSyncCheckpoint>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<JiraSource>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<Document>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<Section>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<GitCommit>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<GitCommitFileChange>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<GitChangeCheckpoint>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<PullRequest>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<PullRequestCommit>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<GitHubSource>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
        modelBuilder.Entity<GitHubSyncCheckpoint>().HasQueryFilter(e =>
            ScopedWorkspaceId == null || e.WorkspaceId == ScopedWorkspaceId);
    }
}

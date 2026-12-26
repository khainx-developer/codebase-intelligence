using CodebaseIntelligence.Application.Abstractions;
using CodebaseIntelligence.Application.Abstractions.Audit;
using CodebaseIntelligence.Application.Abstractions.Documentation;
using CodebaseIntelligence.Application.Abstractions.Documents;
using CodebaseIntelligence.Application.Abstractions.Git;
using CodebaseIntelligence.Application.Abstractions.GitHub;
using CodebaseIntelligence.Application.Abstractions.Ingestion;
using CodebaseIntelligence.Application.Abstractions.Jira;
using CodebaseIntelligence.Application.Abstractions.Knowledge;
using CodebaseIntelligence.Application.Abstractions.Linking;
using CodebaseIntelligence.Application.Abstractions.Query;
using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Application.Abstractions.Requirements;
using CodebaseIntelligence.Application.Abstractions.Retrieval;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using CodebaseIntelligence.Application.GitHub;
using CodebaseIntelligence.Application.Jira;
using CodebaseIntelligence.Application.Linking;
using CodebaseIntelligence.Infrastructure.Access;
using CodebaseIntelligence.Infrastructure.Artifacts;
using CodebaseIntelligence.Infrastructure.Documents;
using CodebaseIntelligence.Infrastructure.Git;
using CodebaseIntelligence.Infrastructure.GitHub;
using CodebaseIntelligence.Infrastructure.Ingestion;
using CodebaseIntelligence.Infrastructure.Jira;
using CodebaseIntelligence.Infrastructure.Knowledge;
using CodebaseIntelligence.Infrastructure.Linking;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.Infrastructure.Query;
using CodebaseIntelligence.Infrastructure.Registration;
using CodebaseIntelligence.Infrastructure.Secrets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<DatabaseOptions>()
            .Bind(configuration.GetSection(DatabaseOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddOptions<ArtifactStoreOptions>()
            .Bind(configuration.GetSection(ArtifactStoreOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton<IArtifactStore, LocalFileArtifactStore>();

        services.AddScoped<ICurrentWorkspace, CurrentWorkspaceScope>();

        services.AddDbContext<AppDbContext>((sp, options) =>
            options.UseNpgsql(sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString));

        services.AddHealthChecks()
            .AddNpgSql(
                sp => sp.GetRequiredService<IOptions<DatabaseOptions>>().Value.ConnectionString,
                name: "postgres",
                tags: ["ready"]);

        services.AddOptions<RegistrationOptions>()
            .Bind(configuration.GetSection(RegistrationOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IWorkspaceService, WorkspaceService>();
        services.AddScoped<IRepositoryService, RepositoryService>();
        services.AddScoped<IIngestionService, IngestionService>();
        services.AddScoped<IIngestionStore, IngestionStore>();
        services.AddScoped<IKnowledgeReader, KnowledgeReader>();
        services.AddScoped<IRelationshipReader, RelationshipReader>();
        services.AddScoped<IKnowledgeQueryService, KnowledgeQueryService>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddScoped<IKnowledgeIndexStore, KnowledgeIndexStore>();
        services.AddScoped<IInterpretationStore, InterpretationStore>();
        services.AddScoped<IInterpretationReviewService, InterpretationReviewService>();
        services.AddScoped<IChunkSearchStore, ChunkSearchStore>();
        services.AddScoped<IGraphReader, GraphReader>();
        services.AddScoped<IIssueStore, IssueStore>();
        services.AddScoped<IJiraSourceStore, JiraSourceStore>();
        services.AddScoped<IJiraSourceService, JiraSourceService>();
        services.AddScoped<IGitChangeStore, GitChangeStore>();
        services.AddScoped<IPullRequestStore, PullRequestStore>();
        services.AddScoped<IGitHubSourceStore, GitHubSourceStore>();
        services.AddScoped<IGitHubSourceService, GitHubSourceService>();
        services.AddOptions<SecretStoreOptions>().Bind(configuration.GetSection(SecretStoreOptions.SectionName));
        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton<ISecretStore, DpapiSecretStore>();
        }
        else
        {
            services.AddSingleton<ISecretStore, UnavailableSecretStore>();
        }
        services.AddScoped<IDocumentStore, DocumentStore>();
        services.AddScoped<ILinkStore, LinkStore>();
        services.AddScoped<IExplicitLinkService, ExplicitLinkService>();

        services.AddOptions<ContextLimitsOptions>()
            .Bind(configuration.GetSection(ContextLimitsOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<ContextLimitsOptions>>().Value);
        services.AddScoped<IIssueReader, IssueReader>();
        services.AddScoped<IDocumentReader, DocumentReader>();
        services.AddScoped<IIssueLinkReader, IssueLinkReader>();
        services.AddScoped<IRequirementService, RequirementService>();
        services.AddScoped<IDocumentationService, DocumentationService>();

        return services;
    }
}


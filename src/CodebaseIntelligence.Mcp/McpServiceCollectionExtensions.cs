using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.Mcp;

public static class McpServiceCollectionExtensions
{
    // Agents read these instructions at connect time, so they decide when to call the tools instead of grep.
    private const string ServerInstructions =
        "Use before Grep or Read. For how something works or where a business rule lives, call get_knowledge_context " +
        "with a plain question. For a known class or method name, call search_code, then get_symbol, and " +
        "get_dependencies to see what it uses. For specs call search_documentation; for Jira requirements call " +
        "search_requirements, or get_issue_context for a known issue key. The index can be older than your branch, " +
        "so confirm in the files.";

    public static IServiceCollection AddCodebaseIntelligenceMcp(this IServiceCollection services)
    {
        services.AddScoped<ToolOutcomeRecorder>();
        services.AddMcpServer(options => options.ServerInstructions = ServerInstructions)
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<KnowledgeTools>(McpJsonOptions.Serializer)
            .WithTools<ArchitectureTools>(McpJsonOptions.Serializer)
            .WithTools<RequirementTools>(McpJsonOptions.Serializer)
            .WithTools<DocumentationTools>(McpJsonOptions.Serializer)
            .WithRequestFilters(filters => filters.AddCallToolFilter(AuditCallToolFilter.Apply));
        return services;
    }

    public static IEndpointConventionBuilder MapCodebaseIntelligenceMcp(
        this IEndpointRouteBuilder app,
        string pattern = "/mcp") =>
        app.MapMcp(pattern);
}

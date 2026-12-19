using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.AspNetCore;
using ModelContextProtocol.Protocol;

namespace CodebaseIntelligence.Mcp;

public static class McpServiceCollectionExtensions
{
    public static IServiceCollection AddCodebaseIntelligenceMcp(this IServiceCollection services)
    {
        services.AddScoped<ToolOutcomeRecorder>();
        services.AddMcpServer()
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

using System.Text.Json.Serialization;
using CodebaseIntelligence.Api.Auth;
using CodebaseIntelligence.Api.Endpoints;
using CodebaseIntelligence.Application.Abstractions.Access;
using CodebaseIntelligence.Infrastructure;
using CodebaseIntelligence.Infrastructure.Access;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.Knowledge;
using CodebaseIntelligence.Mcp;
using CodebaseIntelligence.Retrieval;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddKnowledge(builder.Configuration);
builder.Services.AddRetrieval();
builder.Services.AddAccessControl(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICallerContext, HttpCallerContext>();
builder.Services.AddCodebaseIntelligenceMcp();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddAuthentication(ApiKeyAuth.Scheme)
    .AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>(ApiKeyAuth.Scheme, null);

builder.Services.AddSingleton<IAuthorizationMiddlewareResultHandler, ApiKeyAuthorizationResultHandler>();
builder.Services.AddSingleton<IAuthorizationHandler, WorkspaceAccessHandler>();
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(ApiKeyAuth.AdminPolicy, policy =>
        policy.RequireAssertion(ctx =>
            string.Equals(
                ctx.User.FindFirst(ApiKeyAuth.KindClaim)?.Value,
                nameof(ApiKeyKind.Admin),
                StringComparison.Ordinal)));
    options.AddPolicy(ApiKeyAuth.WorkspacePolicy, policy =>
        policy.AddRequirements(new WorkspaceAccessRequirement()));
    options.AddPolicy(ApiKeyAuth.McpPolicy, policy =>
        policy.RequireAssertion(ctx =>
            string.Equals(
                ctx.User.FindFirst(ApiKeyAuth.KindClaim)?.Value,
                nameof(ApiKeyKind.Workspace),
                StringComparison.Ordinal)
            && ctx.User.FindFirst(ApiKeyAuth.WorkspaceClaim)?.Value is not null
            && ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value is not null));
});

builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("CodebaseIntelligence.Api"))
    .WithTracing(t => t.AddAspNetCoreInstrumentation())
    .WithMetrics(m => m.AddAspNetCoreInstrumentation());

if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
{
    builder.Services.AddOpenTelemetry().UseOtlpExporter();
}

var app = builder.Build();

await app.Services.MigrateOnStartupAsync(app.Configuration, app.Lifetime.ApplicationStopping);

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<WorkspaceScopeMiddleware>();

app.MapHealthChecks("/health/live", new() { Predicate = _ => false }).AllowAnonymous();
app.MapHealthChecks("/health", new() { Predicate = check => check.Tags.Contains("ready") }).AllowAnonymous();

app.MapRegistrationEndpoints();
app.MapApiKeyEndpoints();
app.MapJiraSourceEndpoints();
app.MapGitHubSourceEndpoints();
app.MapIngestionEndpoints();
app.MapQueryEndpoints();
app.MapCodebaseIntelligenceMcp("/mcp").RequireAuthorization(ApiKeyAuth.McpPolicy);

app.Run();

public partial class Program;

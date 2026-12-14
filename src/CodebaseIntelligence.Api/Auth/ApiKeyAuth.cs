using System.Security.Claims;
using System.Text.Encodings.Web;
using CodebaseIntelligence.Application.Abstractions.Access;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Api.Auth;

public static class ApiKeyAuth
{
    public const string Scheme = "ApiKey";
    public const string KindClaim = "ci:kind";
    public const string WorkspaceClaim = "ci:workspace";
    public const string AdminPolicy = "Admin";
    public const string WorkspacePolicy = "Workspace";
}

public sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IApiKeyService apiKeys) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var header))
        {
            return AuthenticateResult.NoResult();
        }

        var value = header.ToString();
        if (!value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.Fail("Invalid authorization header.");
        }

        var key = value["Bearer ".Length..].Trim();
        var principal = await apiKeys.AuthenticateAsync(key, Context.RequestAborted);
        if (principal is null)
        {
            return AuthenticateResult.Fail("Invalid API key.");
        }

        var claims = new List<Claim>
        {
            new(ApiKeyAuth.KindClaim, principal.Kind.ToString()),
        };
        if (principal.WorkspaceId is { } ws)
        {
            claims.Add(new Claim(ApiKeyAuth.WorkspaceClaim, ws.Value.ToString()));
        }

        if (principal.KeyId is { } keyId)
        {
            claims.Add(new Claim(ClaimTypes.NameIdentifier, keyId.Value.ToString()));
        }

        var identity = new ClaimsIdentity(claims, ApiKeyAuth.Scheme);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), ApiKeyAuth.Scheme));
    }
}

public sealed class WorkspaceAccessRequirement : IAuthorizationRequirement;

public sealed class WorkspaceAccessHandler : AuthorizationHandler<WorkspaceAccessRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, WorkspaceAccessRequirement requirement)
    {
        var kind = context.User.FindFirst(ApiKeyAuth.KindClaim)?.Value;
        if (!string.Equals(kind, nameof(ApiKeyKind.Workspace), StringComparison.Ordinal))
        {
            return Task.CompletedTask;
        }

        if (context.Resource is not HttpContext http
            || !http.Request.RouteValues.TryGetValue("workspaceId", out var wsObj)
            || wsObj is not string wsRoute
            || !Guid.TryParse(wsRoute, out var routeId))
        {
            return Task.CompletedTask;
        }

        var claimWs = context.User.FindFirst(ApiKeyAuth.WorkspaceClaim)?.Value;
        if (claimWs is not null && Guid.TryParse(claimWs, out var claimId) && claimId == routeId)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

public sealed class ApiKeyAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public async Task HandleAsync(RequestDelegate next, HttpContext context, AuthorizationPolicy policy, PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Challenged)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (authorizeResult.Forbidden)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await _default.HandleAsync(next, context, policy, authorizeResult);
    }
}

public sealed class WorkspaceScopeMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(
        HttpContext context,
        CodebaseIntelligence.Application.Abstractions.ICurrentWorkspace workspace)
    {
        var claim = context.User.FindFirst(ApiKeyAuth.WorkspaceClaim)?.Value;
        if (claim is not null && Guid.TryParse(claim, out var id))
        {
            workspace.WorkspaceId = new CodebaseIntelligence.Domain.Common.WorkspaceId(id);
        }

        await next(context);
    }
}

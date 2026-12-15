using CodebaseIntelligence.Application.Abstractions.Registration;
using CodebaseIntelligence.Domain.Common;
using CodebaseIntelligence.Infrastructure.Persistence;
using CodebaseIntelligence.Infrastructure.Registration;
using CodebaseIntelligence.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

public sealed class RepositoryListTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ListAsync_caps_at_200_with_warning()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IRepositoryService>();
        var ws = await KnowledgeSeeder.EnsureWorkspaceAsync(db, ct: Ct);
        for (var i = 0; i < 201; i++)
        {
            await KnowledgeSeeder.AddRepositoryAsync(db, ws.Id, $"repo-{i:D3}", Ct);
        }

        var result = await service.ListAsync(ws.Id, Ct);
        Assert.Equal(ServiceOutcome.Ok, result.Outcome);
        Assert.NotNull(result.Value);
        Assert.Equal(200, result.Value!.Items.Count);
        Assert.True(result.Value.Truncated);
        Assert.Contains(RepositoryService.RepositoryListCapWarning, result.Value.Warnings);
    }

    [Fact]
    public async Task ListAsync_returns_only_same_workspace()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var service = scope.ServiceProvider.GetRequiredService<IRepositoryService>();
        var wsA = await KnowledgeSeeder.EnsureWorkspaceAsync(db, ct: Ct);
        var wsB = await KnowledgeSeeder.EnsureWorkspaceAsync(db, ct: Ct);
        await KnowledgeSeeder.AddRepositoryAsync(db, wsA.Id, "a", Ct);
        await KnowledgeSeeder.AddRepositoryAsync(db, wsB.Id, "b", Ct);

        var result = await service.ListAsync(wsA.Id, Ct);
        Assert.Single(result.Value!.Items);
        Assert.Equal("a", result.Value.Items[0].Name);
    }
}

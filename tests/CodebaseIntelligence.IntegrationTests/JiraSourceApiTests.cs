using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using CodebaseIntelligence.Application.Abstractions.Secrets;
using Microsoft.Extensions.DependencyInjection;

namespace CodebaseIntelligence.IntegrationTests;

/// <summary>
/// Jira sources over the admin API (ADR 0035). The token is stored with Windows DPAPI, so these tests run only on
/// Windows; on other hosts they are skipped with that reason.
/// </summary>
public sealed class JiraSourceApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static void RequireWindows()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip("The Jira secret store uses Windows DPAPI (ADR 0035).");
        }
    }

    private static string NewProjectKey() => "P" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

    private static string NewToken() => "tok-" + Guid.NewGuid().ToString("N");

    private static async Task<Guid> CreateWorkspaceAsync(HttpClient admin)
    {
        var response = await admin.PostAsJsonAsync("/workspaces", new { name = "jira-" + Guid.NewGuid().ToString("N") }, Ct);
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return ApiFactory.ReadGuid(body, "id");
    }

    private static object SourceBody(string projectKey, string? token) => new
    {
        siteUrl = "https://example.atlassian.net",
        email = "a@b.c",
        projectKey,
        acceptanceCriteriaFieldId = "customfield_10042",
        enabled = true,
        apiToken = token,
    };

    private async Task<ISecretStore> SecretsAsync()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return scope.ServiceProvider.GetRequiredService<ISecretStore>();
    }

    [Fact]
    public async Task Creating_a_source_stores_the_token_and_never_returns_it()
    {
        RequireWindows();
        using var admin = factory.AdminClient();
        var workspace = await CreateWorkspaceAsync(admin);
        var token = NewToken();
        var projectKey = NewProjectKey();

        var created = await admin.PostAsJsonAsync($"/workspaces/{workspace}/jira-sources", SourceBody(projectKey, token), Ct);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var text = await created.Content.ReadAsStringAsync(Ct);
        Assert.DoesNotContain(token, text);
        Assert.Contains("\"tokenSet\":true", text);

        var listed = await admin.GetStringAsync($"/workspaces/{workspace}/jira-sources", Ct);
        Assert.DoesNotContain(token, listed);
        Assert.Contains(projectKey, listed);

        var secrets = await SecretsAsync();
        var id = ApiFactory.ReadGuid(JsonDocument.Parse(text).RootElement, "id");
        Assert.Equal(token, await secrets.GetAsync(Domain.Knowledge.JiraSourceSecrets.NameFor(new Domain.Common.JiraSourceId(id)), Ct));
    }

    [Fact]
    public async Task The_token_is_not_stored_in_plain_text_on_disk()
    {
        RequireWindows();
        using var admin = factory.AdminClient();
        var workspace = await CreateWorkspaceAsync(admin);
        var token = NewToken();

        var created = await admin.PostAsJsonAsync($"/workspaces/{workspace}/jira-sources", SourceBody(NewProjectKey(), token), Ct);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        var file = await File.ReadAllTextAsync(Path.Combine(factory.SecretsRoot, "secrets.json"), Ct);
        Assert.DoesNotContain(token, file);
    }

    [Fact]
    public async Task A_second_source_for_the_same_project_key_is_rejected()
    {
        RequireWindows();
        using var admin = factory.AdminClient();
        var workspace = await CreateWorkspaceAsync(admin);
        var projectKey = NewProjectKey();
        await admin.PostAsJsonAsync($"/workspaces/{workspace}/jira-sources", SourceBody(projectKey, NewToken()), Ct);

        var second = await admin.PostAsJsonAsync($"/workspaces/{workspace}/jira-sources", SourceBody(projectKey, NewToken()), Ct);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task A_source_with_a_non_https_site_is_rejected()
    {
        RequireWindows();
        using var admin = factory.AdminClient();
        var workspace = await CreateWorkspaceAsync(admin);
        var body = new
        {
            siteUrl = "http://example.atlassian.net",
            email = "a@b.c",
            projectKey = NewProjectKey(),
            acceptanceCriteriaFieldId = "",
            enabled = true,
            apiToken = NewToken(),
        };

        var response = await admin.PostAsJsonAsync($"/workspaces/{workspace}/jira-sources", body, Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Updating_without_a_token_keeps_the_stored_token()
    {
        RequireWindows();
        using var admin = factory.AdminClient();
        var workspace = await CreateWorkspaceAsync(admin);
        var token = NewToken();
        var projectKey = NewProjectKey();
        var created = await admin.PostAsJsonAsync($"/workspaces/{workspace}/jira-sources", SourceBody(projectKey, token), Ct);
        var id = ApiFactory.ReadGuid(JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct)).RootElement, "id");

        var updated = await admin.PutAsJsonAsync(
            $"/workspaces/{workspace}/jira-sources/{id}",
            new
            {
                siteUrl = "https://renamed.atlassian.net",
                email = "a@b.c",
                projectKey,
                acceptanceCriteriaFieldId = "customfield_10042",
                enabled = false,
                apiToken = (string?)null,
            },
            Ct);

        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var text = await updated.Content.ReadAsStringAsync(Ct);
        Assert.Contains("\"tokenSet\":true", text);
        Assert.Contains("https://renamed.atlassian.net", text);
        Assert.DoesNotContain(token, text);
        Assert.Equal(token, await (await SecretsAsync()).GetAsync(Domain.Knowledge.JiraSourceSecrets.NameFor(new Domain.Common.JiraSourceId(id)), Ct));
    }

    [Fact]
    public async Task Changing_the_project_key_of_a_source_is_rejected()
    {
        RequireWindows();
        using var admin = factory.AdminClient();
        var workspace = await CreateWorkspaceAsync(admin);
        var created = await admin.PostAsJsonAsync($"/workspaces/{workspace}/jira-sources", SourceBody(NewProjectKey(), NewToken()), Ct);
        var id = ApiFactory.ReadGuid(JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct)).RootElement, "id");

        var response = await admin.PutAsJsonAsync(
            $"/workspaces/{workspace}/jira-sources/{id}",
            SourceBody(NewProjectKey(), null),
            Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Deleting_a_source_removes_its_row_and_its_token()
    {
        RequireWindows();
        using var admin = factory.AdminClient();
        var workspace = await CreateWorkspaceAsync(admin);
        var created = await admin.PostAsJsonAsync($"/workspaces/{workspace}/jira-sources", SourceBody(NewProjectKey(), NewToken()), Ct);
        var id = ApiFactory.ReadGuid(JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct)).RootElement, "id");
        var name = Domain.Knowledge.JiraSourceSecrets.NameFor(new Domain.Common.JiraSourceId(id));

        var deleted = await admin.DeleteAsync($"/workspaces/{workspace}/jira-sources/{id}", Ct);

        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.False(await (await SecretsAsync()).ExistsAsync(name, Ct));
        Assert.DoesNotContain(id.ToString(), await admin.GetStringAsync($"/workspaces/{workspace}/jira-sources", Ct));
    }

    [Fact]
    public async Task Jira_source_routes_need_the_admin_key()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"/workspaces/{Guid.NewGuid()}/jira-sources", Ct);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

using Microsoft.Extensions.Options;

namespace CodebaseIntelligence.Connectors.Jira;

internal sealed class JiraOptionsValidator : IValidateOptions<JiraOptions>
{
    public ValidateOptionsResult Validate(string? name, JiraOptions options)
    {
        // A disabled connector must not stop hosts that do not use Jira from starting.
        if (!options.Enabled)
        {
            return ValidateOptionsResult.Success;
        }

        var failures = new List<string>();

        if (!Uri.TryCreate(options.SiteUrl, UriKind.Absolute, out var site) || site.Scheme != Uri.UriSchemeHttps)
        {
            failures.Add("Jira:SiteUrl must be an absolute https URL.");
        }

        if (string.IsNullOrWhiteSpace(options.Email))
        {
            failures.Add("Jira:Email is required.");
        }

        if (string.IsNullOrWhiteSpace(options.ApiToken))
        {
            failures.Add("Jira:ApiToken is required; supply it through the Jira__ApiToken environment variable or user secrets.");
        }

        if (options.ProjectKeys.Count == 0 || options.ProjectKeys.Any(string.IsNullOrWhiteSpace))
        {
            failures.Add("Jira:ProjectKeys must list at least one non-empty project key.");
        }

        if (string.IsNullOrWhiteSpace(options.AcceptanceCriteriaFieldId))
        {
            failures.Add("Jira:AcceptanceCriteriaFieldId is required.");
        }

        if (!Guid.TryParse(options.WorkspaceId, out var workspace) || workspace == Guid.Empty)
        {
            failures.Add("Jira:WorkspaceId must be a non-empty GUID.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

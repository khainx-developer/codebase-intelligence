using CodebaseIntelligence.Application.Jira;

namespace CodebaseIntelligence.UnitTests.Jira;

public sealed class JiraSourceValidationTests
{
    private const string Site = "https://example.atlassian.net";
    private const string Email = "a@b.c";

    private static string? Check(
        string site = Site,
        string email = Email,
        string projectKey = "PAY",
        string fieldId = "customfield_10042",
        string? token = "tok-123",
        bool tokenRequired = true) =>
        JiraSourceValidation.Validate(site, email, projectKey, fieldId, token, tokenRequired);

    [Fact]
    public void A_complete_source_is_valid()
    {
        Assert.Null(Check());
    }

    [Theory]
    [InlineData("http://example.atlassian.net")]
    [InlineData("example.atlassian.net")]
    [InlineData("not a url")]
    [InlineData("")]
    public void Site_must_be_an_absolute_https_url(string site)
    {
        Assert.NotNull(Check(site: site));
    }

    [Theory]
    [InlineData("")]
    [InlineData("no-at-sign")]
    [InlineData("two words@b.c")]
    public void Email_must_look_like_an_account_email(string email)
    {
        Assert.NotNull(Check(email: email));
    }

    [Theory]
    [InlineData("pay")]
    [InlineData("1PAY")]
    [InlineData("P")]
    [InlineData("PAY-1")]
    public void Project_key_must_be_uppercase_letters_and_digits_starting_with_a_letter(string projectKey)
    {
        Assert.NotNull(Check(projectKey: projectKey));
    }

    [Theory]
    [InlineData("customfield")]
    [InlineData("Acceptance Criteria")]
    public void Acceptance_criteria_field_must_be_empty_or_a_custom_field_id(string fieldId)
    {
        Assert.NotNull(Check(fieldId: fieldId));
    }

    [Fact]
    public void Acceptance_criteria_field_may_be_empty()
    {
        Assert.Null(Check(fieldId: string.Empty));
    }

    [Fact]
    public void A_new_source_needs_a_token()
    {
        Assert.NotNull(Check(token: null, tokenRequired: true));
    }

    [Fact]
    public void An_update_without_a_token_is_valid()
    {
        Assert.Null(Check(token: null, tokenRequired: false));
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("tab\there")]
    public void A_token_with_whitespace_is_rejected(string token)
    {
        Assert.NotNull(Check(token: token));
    }

    [Fact]
    public void A_token_longer_than_512_characters_is_rejected()
    {
        Assert.NotNull(Check(token: new string('x', 513)));
    }
}

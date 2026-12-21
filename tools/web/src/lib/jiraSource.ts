export interface JiraSourceForm {
  siteUrl: string;
  email: string;
  projectKey: string;
  acceptanceCriteriaFieldId: string;
  apiToken: string;
}

// Mirrors the API rules in JiraSourceValidation. The server is the authority; this gives the user feedback first.
const HTTPS_SITE = /^https:\/\/[^\s/]+/;
const EMAIL = /^[^\s@]+@[^\s@]+\.[^\s@]+$/;
const PROJECT_KEY = /^[A-Z][A-Z0-9]{1,31}$/;
const CUSTOM_FIELD = /^customfield_\d{1,10}$/;

export function validateJiraSourceForm(form: JiraSourceForm, mode: "create" | "edit"): string | null {
  if (!HTTPS_SITE.test(form.siteUrl.trim())) {
    return "Site URL must start with https://, for example https://example.atlassian.net.";
  }
  if (!EMAIL.test(form.email.trim())) {
    return "Email must be the Atlassian account email.";
  }
  if (mode === "create" && !PROJECT_KEY.test(form.projectKey.trim())) {
    return "Project key must be uppercase letters and digits, starting with a letter, for example PAY.";
  }
  const field = form.acceptanceCriteriaFieldId.trim();
  if (field !== "" && !CUSTOM_FIELD.test(field)) {
    return "Acceptance criteria field must be empty or a custom field id such as customfield_10042.";
  }
  const token = form.apiToken.trim();
  if (mode === "create" && token === "") {
    return "An API token is required for a new Jira source.";
  }
  if (token !== "" && /\s/.test(token)) {
    return "API token must contain no spaces.";
  }
  return null;
}

import { describe, expect, it } from "vitest";
import { validateJiraSourceForm, type JiraSourceForm } from "./jiraSource";

const valid: JiraSourceForm = {
  siteUrl: "https://example.atlassian.net",
  email: "a@b.c",
  projectKey: "PAY",
  acceptanceCriteriaFieldId: "customfield_10042",
  apiToken: "tok-123",
};

describe("validateJiraSourceForm", () => {
  it("accepts a complete new source", () => {
    expect(validateJiraSourceForm(valid, "create")).toBeNull();
  });

  it("requires https for the site", () => {
    expect(validateJiraSourceForm({ ...valid, siteUrl: "http://example.atlassian.net" }, "create")).not.toBeNull();
  });

  it("requires a token for a new source but not for an edit", () => {
    expect(validateJiraSourceForm({ ...valid, apiToken: "" }, "create")).not.toBeNull();
    expect(validateJiraSourceForm({ ...valid, apiToken: "" }, "edit")).toBeNull();
  });

  it("rejects a token with spaces", () => {
    expect(validateJiraSourceForm({ ...valid, apiToken: "has space" }, "edit")).not.toBeNull();
  });

  it("checks the project key only when creating, since it cannot change", () => {
    expect(validateJiraSourceForm({ ...valid, projectKey: "pay" }, "create")).not.toBeNull();
    expect(validateJiraSourceForm({ ...valid, projectKey: "pay" }, "edit")).toBeNull();
  });

  it("allows an empty acceptance criteria field but rejects a non-custom-field id", () => {
    expect(validateJiraSourceForm({ ...valid, acceptanceCriteriaFieldId: "" }, "create")).toBeNull();
    expect(validateJiraSourceForm({ ...valid, acceptanceCriteriaFieldId: "Acceptance Criteria" }, "create")).not.toBeNull();
  });
});

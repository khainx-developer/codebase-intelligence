import { describe, expect, it } from "vitest";
import { ApiError } from "../api/client";
import { WORKSPACE_KEY_REQUIRED_MESSAGE, messageForAdminError, messageForError } from "./errors";

describe("messageForError (SEC-5)", () => {
  it("gives a 401 and a 404 different messages", () => {
    const unauthorized = messageForError(new ApiError(401));
    const notFound = messageForError(new ApiError(404));
    expect(unauthorized).toContain("missing, invalid, revoked or expired");
    expect(notFound).toContain("another workspace");
    expect(unauthorized).not.toBe(notFound);
  });

  it("shows the API's own error text for a refused request", () => {
    expect(messageForError(new ApiError(400, "Location must be a local path or a git URL."))).toBe(
      "Location must be a local path or a git URL.",
    );
    expect(messageForError(new ApiError(409))).toContain("HTTP 409");
  });

  it("reports an unreachable API and cancelled requests", () => {
    expect(messageForError(new TypeError("fetch failed"))).toContain("could not be reached");
    expect(messageForError(Object.assign(new Error("aborted"), { name: "AbortError" }))).toBe(
      "The request was cancelled.",
    );
  });
});

describe("workspace key hint", () => {
  it("points the admin to API keys", () => {
    expect(WORKSPACE_KEY_REQUIRED_MESSAGE).toBe("Create a workspace key in API keys to use this");
  });
});

describe("messageForAdminError", () => {
  it("asks for the admin secret on 401, not a workspace key", () => {
    const message = messageForAdminError(new ApiError(401));
    expect(message).toContain("admin secret");
    expect(message).not.toContain("workspace");
  });

  it("falls back to the general message for other statuses", () => {
    expect(messageForAdminError(new ApiError(404))).toBe(messageForError(new ApiError(404)));
  });
});

import { describe, expect, it } from "vitest";
import { ApiError } from "../api/client";
import { INVALID_SECRET_MESSAGE, signInResultFor } from "./signin";

describe("signInResultFor", () => {
  it("signs in when the workspace list call succeeded", () => {
    expect(signInResultFor(null)).toEqual({ kind: "signed-in" });
  });

  it("rejects a 401 with the fixed invalid-secret message", () => {
    expect(signInResultFor(new ApiError(401))).toEqual({ kind: "rejected", message: INVALID_SECRET_MESSAGE });
    expect(INVALID_SECRET_MESSAGE).toBe("Admin secret is not valid.");
  });

  it("tells a workspace key apart from a wrong secret (404 on an admin route)", () => {
    const result = signInResultFor(new ApiError(404));
    expect(result.kind).toBe("rejected");
    expect(result).not.toEqual({ kind: "rejected", message: INVALID_SECRET_MESSAGE });
  });

  it("reports an unreachable API as a failure, not as a wrong secret", () => {
    const result = signInResultFor(new TypeError("fetch failed"));
    expect(result.kind).toBe("failed");
    expect(signInResultFor(new ApiError(500)).kind).toBe("failed");
  });
});

import { describe, expect, it } from "vitest";
import { keyStatus } from "./keys";

describe("keyStatus (FR-10)", () => {
  const now = new Date("2026-12-20T00:00:00Z");

  it("marks revoked keys as revoked even when they have not expired", () => {
    expect(keyStatus({ revokedAt: "2026-12-01T00:00:00Z", expiresAt: null }, now)).toBe("Revoked");
  });

  it("marks keys past their expiry as expired", () => {
    expect(keyStatus({ revokedAt: null, expiresAt: "2026-12-19T00:00:00Z" }, now)).toBe("Expired");
  });

  it("marks other keys as active", () => {
    expect(keyStatus({ revokedAt: null, expiresAt: null }, now)).toBe("Active");
    expect(keyStatus({ revokedAt: null, expiresAt: "2027-01-01T00:00:00Z" }, now)).toBe("Active");
  });
});

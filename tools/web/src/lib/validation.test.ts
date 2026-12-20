import { describe, expect, it } from "vitest";
import { isFullCommitSha, parseOptionalInt, requireText, validateDepth } from "./validation";
import { idOf } from "./ids";

describe("validation", () => {
  it("accepts only a full 40-character hexadecimal commit SHA", () => {
    expect(isFullCommitSha("0123456789abcdef0123456789abcdef01234567")).toBe(true);
    expect(isFullCommitSha("0123456")).toBe(false);
    expect(isFullCommitSha("g123456789abcdef0123456789abcdef01234567")).toBe(false);
  });

  it("limits dependency depth to 1 through 3", () => {
    expect(validateDepth(1)).toBeNull();
    expect(validateDepth(3)).toBeNull();
    expect(validateDepth(0)).not.toBeNull();
    expect(validateDepth(4)).not.toBeNull();
    expect(validateDepth(1.5)).not.toBeNull();
  });

  it("parses optional integers and flags non-integers as NaN", () => {
    expect(parseOptionalInt("")).toBeUndefined();
    expect(parseOptionalInt(" 42 ")).toBe(42);
    expect(Number.isNaN(parseOptionalInt("4.5"))).toBe(true);
    expect(Number.isNaN(parseOptionalInt("abc"))).toBe(true);
  });

  it("requires non-blank text", () => {
    expect(requireText("   ", "Name")).toBe("Name is required.");
    expect(requireText("x", "Name")).toBeNull();
  });

  it("reads an ID whether the API writes it as a GUID or as { value }", () => {
    expect(idOf("abc")).toBe("abc");
    expect(idOf({ value: "abc" })).toBe("abc");
  });
});

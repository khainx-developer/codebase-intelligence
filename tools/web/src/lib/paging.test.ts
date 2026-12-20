import { describe, expect, it } from "vitest";
import { MAX_PAGE_LIMIT, appendPage, clampLimit, hasMorePages } from "./paging";

describe("clampLimit (NFR-3)", () => {
  it("never asks for more than 200 items", () => {
    expect(clampLimit(500)).toBe(MAX_PAGE_LIMIT);
    expect(clampLimit(200)).toBe(200);
  });

  it("never asks for fewer than one item, and uses 50 when unset", () => {
    expect(clampLimit(0)).toBe(1);
    expect(clampLimit(-3)).toBe(1);
    expect(clampLimit(undefined)).toBe(50);
    expect(clampLimit(Number.NaN)).toBe(50);
  });
});

describe("cursor paging", () => {
  it("appends each page to the items already shown", () => {
    const first = { items: ["a", "b"], nextCursor: "c1" };
    const second = { items: ["c"], nextCursor: null };
    const shown = appendPage([], first);
    expect(hasMorePages(first)).toBe(true);
    expect(appendPage(shown, second)).toEqual(["a", "b", "c"]);
    expect(hasMorePages(second)).toBe(false);
  });

  it("treats no page as having no more items", () => {
    expect(hasMorePages(null)).toBe(false);
    expect(hasMorePages({ nextCursor: "" })).toBe(false);
  });
});

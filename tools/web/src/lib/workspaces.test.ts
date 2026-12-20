import { describe, expect, it } from "vitest";
import type { WorkspaceDto } from "../api/types";
import { filterWorkspacesByName, mergeWorkspacePage } from "./workspaces";

const ws = (id: string, name: string): WorkspaceDto => ({ id, name, createdAt: "2026-12-20T00:00:00Z" });

describe("mergeWorkspacePage", () => {
  it("appends the next page in order", () => {
    expect(mergeWorkspacePage([ws("1", "a")], [ws("2", "b")]).map((w) => w.id)).toEqual(["1", "2"]);
  });

  it("does not repeat a workspace already shown", () => {
    const merged = mergeWorkspacePage([ws("1", "a"), ws("2", "b")], [ws("2", "b"), ws("3", "c")]);
    expect(merged.map((w) => w.id)).toEqual(["1", "2", "3"]);
  });

  it("treats { value } ids and plain ids as the same id", () => {
    const merged = mergeWorkspacePage([ws("1", "a")], [{ ...ws("x", "a"), id: { value: "1" } }]);
    expect(merged).toHaveLength(1);
  });
});

describe("filterWorkspacesByName", () => {
  const all = [ws("1", "Payments"), ws("2", "Orders"), ws("3", "payroll")];

  it("matches part of the name, ignoring case", () => {
    expect(filterWorkspacesByName(all, "PAY").map((w) => w.name)).toEqual(["Payments", "payroll"]);
  });

  it("returns everything for a blank search", () => {
    expect(filterWorkspacesByName(all, "  ")).toHaveLength(3);
  });
});

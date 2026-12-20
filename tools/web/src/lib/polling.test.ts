import { describe, expect, it } from "vitest";
import { POLL_INTERVAL_MS, isTerminalStatus, shouldKeepPolling } from "./polling";

describe("job polling (NFR-4)", () => {
  it("polls every 5 seconds", () => {
    expect(POLL_INTERVAL_MS).toBe(5000);
  });

  it("treats Succeeded and Failed as terminal, and Queued and Running as not", () => {
    expect(isTerminalStatus("Succeeded")).toBe(true);
    expect(isTerminalStatus("Failed")).toBe(true);
    expect(isTerminalStatus("Queued")).toBe(false);
    expect(isTerminalStatus("Running")).toBe(false);
  });

  it("keeps polling only while a non-terminal job is being watched", () => {
    expect(shouldKeepPolling(null)).toBe(false);
    expect(shouldKeepPolling({ status: "Queued" })).toBe(true);
    expect(shouldKeepPolling({ status: "Running" })).toBe(true);
    expect(shouldKeepPolling({ status: "Succeeded" })).toBe(false);
    expect(shouldKeepPolling({ status: "Failed" })).toBe(false);
  });
});

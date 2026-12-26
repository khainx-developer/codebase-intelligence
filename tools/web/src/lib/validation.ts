// FR-6: a commit id, when given, must be the full 40-character hexadecimal form.
const FULL_SHA = /^[0-9a-fA-F]{40}$/;

export function isFullCommitSha(value: string): boolean {
  return FULL_SHA.test(value.trim());
}

// FR-15: dependency depth is 1 to 3, the API maximum.
export function validateDepth(depth: number): string | null {
  if (!Number.isInteger(depth) || depth < 1 || depth > 3) {
    return "Depth must be a whole number from 1 to 3.";
  }
  return null;
}

export function parseOptionalInt(value: string): number | undefined {
  const trimmed = value.trim();
  if (trimmed === "") {
    return undefined;
  }
  const parsed = Number(trimmed);
  return Number.isInteger(parsed) ? parsed : Number.NaN;
}

export function requireText(value: string, label: string): string | null {
  return value.trim() === "" ? `${label} is required.` : null;
}

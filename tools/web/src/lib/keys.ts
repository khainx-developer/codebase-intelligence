export type KeyStatus = "Active" | "Revoked" | "Expired";

// FR-10: the list shows revoked state. A key past its expiry is shown as expired.
export function keyStatus(key: { revokedAt: string | null; expiresAt: string | null }, now: Date): KeyStatus {
  if (key.revokedAt !== null) {
    return "Revoked";
  }
  if (key.expiresAt !== null && new Date(key.expiresAt).getTime() <= now.getTime()) {
    return "Expired";
  }
  return "Active";
}

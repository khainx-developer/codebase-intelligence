/**
 * @param {string} versionString
 * @returns {{ ok: boolean, major: number }}
 */
export function checkNodeVersionString(versionString) {
  const major = Number.parseInt(versionString.split(".")[0], 10);
  return { ok: major >= 22, major };
}

/** @returns {{ ok: boolean, major: number }} */
export function checkNodeVersion() {
  return checkNodeVersionString(process.versions.node);
}

export const ANALYZER_VERSION = "1.0.0";
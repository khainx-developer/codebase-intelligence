import fs from "node:fs";
import path from "node:path";
import {
  isInsideRoot,
  isSourceFile,
  normalizeRoot,
  toRelative,
  MAX_FILE_BYTES,
  SKIP_DIR_NAMES,
} from "./paths.js";

/**
 * @typedef {import('./context.js').Diagnostic} Diagnostic
 */

/**
 * @param {string} rootPath
 * @returns {{ sources: string[], packageJsons: string[], tsconfigs: string[], diagnostics: Diagnostic[] }}
 */
export function discoverFiles(rootPath) {
  const root = normalizeRoot(rootPath);
  /** @type {string[]} */
  const sources = [];
  /** @type {string[]} */
  const packageJsons = [];
  /** @type {string[]} */
  const tsconfigs = [];
  /** @type {Diagnostic[]} */
  const diagnostics = [];

  /**
   * @param {string} directory
   */
  function walk(directory) {
    let entries;
    try {
      entries = fs.readdirSync(directory, { withFileTypes: true });
    } catch {
      return;
    }

    for (const entry of entries) {
      if (entry.isSymbolicLink()) {
        continue;
      }

      const fullPath = path.join(directory, entry.name);
      if (entry.isDirectory()) {
        if (SKIP_DIR_NAMES.has(entry.name)) {
          continue;
        }
        walk(fullPath);
        continue;
      }

      if (!entry.isFile()) {
        continue;
      }

      const relative = toRelative(root, fullPath);
      if (!isInsideRoot(relative)) {
        continue;
      }

      const base = entry.name;
      if (base === "package.json") {
        packageJsons.push(relative);
        continue;
      }

      if (base === "tsconfig.json" || base.endsWith("/tsconfig.json")) {
        tsconfigs.push(relative);
        continue;
      }

      if (base === "tsconfig.json" || /^tsconfig\..*\.json$/.test(base)) {
        tsconfigs.push(relative);
        continue;
      }

      if (!isSourceFile(root, fullPath)) {
        continue;
      }

      try {
        const stat = fs.statSync(fullPath);
        if (stat.size > MAX_FILE_BYTES) {
          diagnostics.push({
            severity: "Info",
            code: "file-too-large",
            message: `Skipping file larger than ${MAX_FILE_BYTES} bytes.`,
            path: relative,
            line: 1,
          });
          continue;
        }
      } catch {
        continue;
      }

      sources.push(relative);
    }
  }

  walk(root);
  sources.sort((a, b) => a.localeCompare(b, undefined, { sensitivity: "variant" }));
  packageJsons.sort((a, b) => a.localeCompare(b, undefined, { sensitivity: "variant" }));
  tsconfigs.sort((a, b) => a.localeCompare(b, undefined, { sensitivity: "variant" }));
  return { sources, packageJsons, tsconfigs, diagnostics };
}
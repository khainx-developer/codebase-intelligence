import path from "node:path";
import fs from "node:fs";

const SOURCE_EXTENSIONS = new Set([".ts", ".tsx", ".mts", ".cts", ".js", ".jsx", ".mjs", ".cjs"]);
const SKIP_DIR_NAMES = new Set(["node_modules", "dist", ".git"]);
const MAX_FILE_BYTES = 2 * 1024 * 1024;

/**
 * @param {string} rootPath
 */
export function normalizeRoot(rootPath) {
  return path.resolve(rootPath);
}

/**
 * @param {string} rootPath
 * @param {string} fullPath
 */
export function toRelative(rootPath, fullPath) {
  const relative = path.relative(rootPath, fullPath);
  return relative.split(path.sep).join("/");
}

/**
 * @param {string} relativePath
 */
export function isInsideRoot(relativePath) {
  return (
    relativePath.length > 0 &&
    !path.isAbsolute(relativePath) &&
    !relativePath.startsWith("..") &&
    relativePath !== "."
  );
}

/**
 * @param {string} fileName
 */
export function isDeclarationFile(fileName) {
  return fileName.endsWith(".d.ts") || fileName.endsWith(".d.mts") || fileName.endsWith(".d.cts");
}

/**
 * @param {string} fileName
 */
export function isMinified(fileName) {
  return fileName.endsWith(".min.js");
}

/**
 * @param {string} fullPath
 */
export function isGeneratedHeader(fullPath) {
  try {
    const text = fs.readFileSync(fullPath, "utf8");
    const header = text.split(/\r?\n/, 5).join("\n");
    return /@generated/i.test(header) || /auto-generated/i.test(header);
  } catch {
    return false;
  }
}

/**
 * @param {string} fullPath
 */
export function languageForPath(relativePath) {
  const lower = relativePath.toLowerCase();
  if (lower.endsWith(".ts") || lower.endsWith(".tsx") || lower.endsWith(".mts") || lower.endsWith(".cts")) {
    return "TypeScript";
  }
  if (lower.endsWith(".js") || lower.endsWith(".jsx") || lower.endsWith(".mjs") || lower.endsWith(".cjs")) {
    return "JavaScript";
  }
  return "Unknown";
}

/**
 * @param {string} rootPath
 * @param {string} fullPath
 */
export function isSourceFile(rootPath, fullPath) {
  const base = path.basename(fullPath);
  const ext = path.extname(base);
  if (!SOURCE_EXTENSIONS.has(ext)) {
    return false;
  }
  if (isDeclarationFile(base) || isMinified(base)) {
    return false;
  }
  const relative = toRelative(rootPath, fullPath);
  if (!isInsideRoot(relative)) {
    return false;
  }
  const segments = relative.split("/");
  if (segments.some((s) => SKIP_DIR_NAMES.has(s))) {
    return false;
  }
  if (isGeneratedHeader(fullPath)) {
    return false;
  }
  return true;
}

export { MAX_FILE_BYTES, SKIP_DIR_NAMES };
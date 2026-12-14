import { packageKey, projectKey } from "./keys.js";

const DEPENDENCY_FIELDS = ["dependencies", "devDependencies", "peerDependencies", "optionalDependencies"];

/**
 * @param {string} relativePath
 * @param {string} text
 * @param {ReturnType<typeof import('./context.js').createContext>} ctx
 */
export function extractPackageJson(relativePath, text, ctx) {
  /** @type {Record<string, unknown>} */
  let parsed;
  try {
    parsed = JSON.parse(text);
  } catch (ex) {
    ctx.addDiagnostic({
      severity: "Warning",
      code: "package-json-invalid",
      message: ex instanceof Error ? ex.message : "Invalid package.json",
      path: relativePath,
      line: 1,
    });
    return;
  }

  if (!parsed || typeof parsed !== "object" || Array.isArray(parsed)) {
    ctx.addDiagnostic({
      severity: "Warning",
      code: "package-json-invalid",
      message: "package.json is not a JSON object.",
      path: relativePath,
      line: 1,
    });
    return;
  }

  const lineCount = text.split(/\r?\n/).length;
  const projKey = projectKey(relativePath);
  ctx.addSymbol({
    key: projKey,
    name: relativePath,
    qualifiedName: relativePath,
    kind: "Project",
    language: "Unknown",
    parentKey: null,
    signature: null,
    accessibility: null,
    evidence: { path: relativePath, startLine: 1, endLine: lineCount },
    extractionMethod: "package-json",
  });

  for (const field of DEPENDENCY_FIELDS) {
    const value = parsed[field];
    if (!value || typeof value !== "object" || Array.isArray(value)) {
      continue;
    }

    for (const [name, versionValue] of Object.entries(value)) {
      const version = typeof versionValue === "string" ? versionValue : null;
      const line = findPropertyLine(text, name) ?? 1;
      const pkgKey = packageKey(name);

      if (!ctx.containsSymbol(pkgKey)) {
        ctx.addSymbol({
          key: pkgKey,
          name,
          qualifiedName: name,
          kind: "Package",
          language: "Unknown",
          parentKey: null,
          signature: version,
          accessibility: null,
          evidence: { path: relativePath, startLine: line, endLine: line },
          extractionMethod: "package-json",
        });
      }

      ctx.addRelationship({
        sourceKey: projKey,
        type: "DependsOn",
        targetKey: pkgKey,
        origin: "Deterministic",
        confidence: "High",
        evidence: { path: relativePath, startLine: line, endLine: line },
        extractionMethod: "package-json",
      });
    }
  }
}

/**
 * @param {string} text
 * @param {string} propertyName
 */
function findPropertyLine(text, propertyName) {
  const lines = text.split(/\r?\n/);
  for (let i = 0; i < lines.length; i++) {
    if (lines[i].includes(`"${propertyName}"`)) {
      return i + 1;
    }
  }
  return null;
}
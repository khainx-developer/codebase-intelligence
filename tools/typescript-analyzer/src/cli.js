#!/usr/bin/env node
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { createContext } from "./context.js";
import { discoverFiles } from "./discovery.js";
import { extractDeclarations } from "./declarations.js";
import { extractImports } from "./imports.js";
import { extractCalls } from "./calls.js";
import { extractPackageJson } from "./packageJson.js";
import { loadPrograms, findProgramForFile } from "./programs.js";
import { buildDocument, serializeDocument } from "./output.js";
import { checkNodeVersion } from "./version.js";
import { normalizeRoot } from "./paths.js";

const nodeCheck = checkNodeVersion();
if (!nodeCheck.ok) {
  process.stderr.write(`Node.js 22 or later is required (found ${process.versions.node}).\n`);
  process.exit(3);
}

const repoRoot = process.argv[2];
if (!repoRoot) {
  process.stderr.write("Usage: node src/cli.js <repositoryRoot>\n");
  process.exit(2);
}

const rootPath = normalizeRoot(repoRoot);
if (!fs.existsSync(rootPath) || !fs.statSync(rootPath).isDirectory()) {
  process.stderr.write(`Repository root '${rootPath}' does not exist.\n`);
  process.exit(2);
}

const ctx = createContext();
const discovery = discoverFiles(rootPath);
for (const diagnostic of discovery.diagnostics) {
  ctx.addDiagnostic(diagnostic);
}

const programs = loadPrograms(rootPath, discovery, ctx);

for (const relativePath of discovery.packageJsons) {
  const fullPath = path.join(rootPath, relativePath);
  const text = fs.readFileSync(fullPath, "utf8");
  extractPackageJson(relativePath, text, ctx);
}

for (const relativePath of discovery.sources) {
  const owned = findProgramForFile(programs, relativePath);
  if (!owned) {
    continue;
  }

  const sourceFile = owned.program.getSourceFile(path.join(rootPath, relativePath));
  if (!sourceFile) {
    continue;
  }

  extractDeclarations(owned, sourceFile, relativePath, ctx);
  extractImports(owned, rootPath, sourceFile, relativePath, ctx);
  extractCalls(owned, rootPath, sourceFile, relativePath, ctx);
}

const document = buildDocument(ctx);
process.stdout.write(serializeDocument(document));
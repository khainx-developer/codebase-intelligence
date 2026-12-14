import path from "node:path";
import ts from "typescript";
import { normalizeRoot, toRelative } from "./paths.js";

/**
 * @typedef {object} OwnedProgram
 * @property {string|null} configPath
 * @property {string[]} fileNames
 * @property {ts.Program} program
 * @property {ts.TypeChecker} checker
 */

/**
 * @param {string} rootPath
 * @param {{ sources: string[], tsconfigs: string[], diagnostics: import('./context.js').ReturnType<typeof import('./context.js').createContext>['diagnostics'] }} discovery
 * @param {ReturnType<typeof import('./context.js').createContext>} ctx
 * @returns {OwnedProgram[]}
 */
export function loadPrograms(rootPath, discovery, ctx) {
  const root = normalizeRoot(rootPath);
  /** @type {Map<string, string|null>} */
  const fileOwners = new Map();

  for (const configRel of discovery.tsconfigs) {
    const configFull = path.join(root, configRel);
    const configDir = path.dirname(configFull);
    const read = ts.readConfigFile(configFull, ts.sys.readFile);
    if (read.error) {
      ctx.addDiagnostic({
        severity: "Warning",
        code: "tsconfig-error",
        message: ts.flattenDiagnosticMessageText(read.error.messageText, "\n"),
        path: configRel,
        line: (read.error.start ?? 0) + 1,
      });
      continue;
    }

    const parsed = ts.parseJsonConfigFileContent(read.config, ts.sys, configDir);
    if (parsed.errors.length > 0) {
      const first = parsed.errors[0];
      ctx.addDiagnostic({
        severity: "Warning",
        code: "tsconfig-error",
        message: ts.flattenDiagnosticMessageText(first.messageText, "\n"),
        path: configRel,
        line: (first.start ?? 0) + 1,
      });
      continue;
    }

    const depth = configRel.split("/").length;
    for (const fileName of parsed.fileNames) {
      const relative = toRelative(root, fileName);
      const existing = fileOwners.get(relative);
      if (existing === undefined) {
        fileOwners.set(relative, configRel);
        continue;
      }
      const existingDepth = existing ? existing.split("/").length : 0;
      if (depth > existingDepth) {
        fileOwners.set(relative, configRel);
      }
    }
  }

  /** @type {Map<string|null, string[]>} */
  const configGroups = new Map();
  for (const source of discovery.sources) {
    const owner = fileOwners.get(source) ?? null;
    const list = configGroups.get(owner) ?? [];
    list.push(path.join(root, source));
    configGroups.set(owner, list);
  }

  /** @type {OwnedProgram[]} */
  const programs = [];

  for (const [configRel, fileNames] of configGroups) {
    if (fileNames.length === 0) {
      continue;
    }

    /** @type {ts.CompilerOptions} */
    let options = {
      allowJs: true,
      checkJs: false,
      skipLibCheck: true,
      noEmit: true,
      target: ts.ScriptTarget.ES2022,
      module: ts.ModuleKind.ESNext,
      moduleResolution: ts.ModuleResolutionKind.Bundler,
    };

    if (configRel) {
      const configFull = path.join(root, configRel);
      const configDir = path.dirname(configFull);
      const read = ts.readConfigFile(configFull, ts.sys.readFile);
      if (!read.error) {
        const parsed = ts.parseJsonConfigFileContent(read.config, ts.sys, configDir);
        if (parsed.errors.length === 0) {
          options = { ...options, ...parsed.options };
        }
      }
    }

    const program = ts.createProgram(fileNames, options);
    programs.push({
      configPath: configRel,
      fileNames: fileNames.map((f) => toRelative(root, f)),
      program,
      checker: program.getTypeChecker(),
    });
  }

  return programs;
}

/**
 * @param {OwnedProgram[]} programs
 * @param {string} relativePath
 */
export function findProgramForFile(programs, relativePath) {
  for (const owned of programs) {
    if (owned.fileNames.includes(relativePath)) {
      return owned;
    }
  }
  return programs[0] ?? null;
}
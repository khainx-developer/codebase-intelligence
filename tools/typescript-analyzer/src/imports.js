import path from "node:path";
import ts from "typescript";
import {
  moduleFileKey,
  moduleKey,
  nodeBuiltinKey,
  packageKey,
} from "./keys.js";
import { lineSpan } from "./lines.js";
import { normalizeRoot, toRelative } from "./paths.js";

/**
 * @param {import('./programs.js').OwnedProgram} owned
 * @param {string} rootPath
 * @param {ts.SourceFile} sourceFile
 * @param {string} relativePath
 * @param {ReturnType<typeof import('./context.js').createContext>} ctx
 */
export function extractImports(owned, rootPath, sourceFile, relativePath, ctx) {
  const root = normalizeRoot(rootPath);
  const modKey = moduleKey(relativePath);
  const compilerOptions = owned.program.getCompilerOptions();

  /**
   * @param {string} specifier
   * @param {ts.Node} node
   */
  function addImport(specifier, node) {
    if (!specifier) {
      return;
    }

    const span = lineSpan(sourceFile, node);
    const evidence = { path: relativePath, ...span };

    if (specifier.startsWith("node:")) {
      const name = specifier.slice("node:".length).split("/")[0];
      ctx.addRelationship({
        sourceKey: modKey,
        type: "Imports",
        targetKey: nodeBuiltinKey(name),
        origin: "Deterministic",
        confidence: "High",
        evidence,
        extractionMethod: "typescript-checker",
      });
      return;
    }

    if (specifier.startsWith(".") || specifier.startsWith("/")) {
      const resolved = ts.resolveModuleName(specifier, sourceFile.fileName, compilerOptions, ts.sys);
      if (resolved.resolvedModule?.resolvedFileName) {
        const targetRel = toRelative(root, resolved.resolvedModule.resolvedFileName);
        const target = moduleKey(targetRel);
        ctx.addRelationship({
          sourceKey: modKey,
          type: "Imports",
          targetKey: target,
          origin: "Deterministic",
          confidence: "High",
          evidence,
          extractionMethod: "typescript-checker",
        });
        return;
      }

      const withoutExt = stripDeclarationExtension(toRelative(root, path.resolve(path.dirname(sourceFile.fileName), specifier)));
      const external = moduleFileKey(withoutExt);
      ctx.unresolvedImports.add(`${relativePath}|${specifier}`);
      ctx.addDiagnostic({
        severity: "Warning",
        code: "unresolved-import",
        message: `Could not resolve import '${specifier}'.`,
        path: relativePath,
        line: span.startLine,
      });
      ctx.addRelationship({
        sourceKey: modKey,
        type: "Imports",
        targetKey: external,
        origin: "Deterministic",
        confidence: "Medium",
        evidence,
        extractionMethod: "typescript-checker",
      });
      return;
    }

    const pkg = packageKey(specifier.split("/")[0]);
    ctx.addRelationship({
      sourceKey: modKey,
      type: "Imports",
      targetKey: pkg,
      origin: "Deterministic",
      confidence: "High",
      evidence,
      extractionMethod: "typescript-checker",
    });
  }

  function visit(node) {
    if (ts.isImportDeclaration(node) && ts.isStringLiteral(node.moduleSpecifier)) {
      addImport(node.moduleSpecifier.text, node);
    } else if (
      ts.isImportEqualsDeclaration(node)
      && ts.isExternalModuleReference(node.moduleReference)
      && ts.isStringLiteral(node.moduleReference.expression)
    ) {
      addImport(node.moduleReference.expression.text, node);
    } else if (ts.isExportDeclaration(node) && node.moduleSpecifier && ts.isStringLiteral(node.moduleSpecifier)) {
      addImport(node.moduleSpecifier.text, node);
    } else if (ts.isCallExpression(node) && node.expression.kind === ts.SyntaxKind.ImportKeyword) {
      const arg = node.arguments[0];
      if (arg && ts.isStringLiteral(arg)) {
        addImport(arg.text, node);
      }
    } else if (ts.isCallExpression(node) && ts.isIdentifier(node.expression) && node.expression.text === "require") {
      const arg = node.arguments[0];
      if (arg && ts.isStringLiteral(arg)) {
        addImport(arg.text, node);
      }
    }

    ts.forEachChild(node, visit);
  }

  visit(sourceFile);
}

/**
 * @param {string} relativePath
 */
function stripDeclarationExtension(relativePath) {
  return relativePath.replace(/\.(tsx?|mts|cts|jsx?|mjs|cjs)$/i, "");
}
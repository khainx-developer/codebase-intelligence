import path from "node:path";
import ts from "typescript";
import {
  declarationKey,
  externalPackageMemberKey,
  moduleKey,
  qualifiedNameForDeclaration,
} from "./keys.js";
import { lineSpan } from "./lines.js";
import { toRelative, normalizeRoot } from "./paths.js";

/**
 * @param {import('./programs.js').OwnedProgram} owned
 * @param {string} rootPath
 * @param {ts.SourceFile} sourceFile
 * @param {string} relativePath
 * @param {ReturnType<typeof import('./context.js').createContext>} ctx
 */
export function extractCalls(owned, rootPath, sourceFile, relativePath, ctx) {
  const root = normalizeRoot(rootPath);
  const { checker } = owned;

  /** @type {Map<ts.Node, string>} */
  const enclosingKeys = new Map();

  /**
   * @param {ts.Node} node
   * @param {string|null} currentKey
   */
  function bindEnclosing(node, currentKey) {
    let nextKey = currentKey;
    if (ts.isFunctionDeclaration(node) && node.name && ts.isSourceFile(node.parent)) {
      const qualified = qualifiedNameForDeclaration(checker, node, relativePath);
      const key = declarationKey(relativePath, qualified);
      enclosingKeys.set(node, key);
      nextKey = key;
    } else if (ts.isMethodDeclaration(node) && node.name) {
      const qualified = qualifiedNameForDeclaration(checker, node, relativePath);
      const key = declarationKey(relativePath, qualified);
      enclosingKeys.set(node, key);
      nextKey = key;
    } else if (ts.isVariableDeclaration(node) && ts.isIdentifier(node.name) && node.initializer
      && (ts.isArrowFunction(node.initializer) || ts.isFunctionExpression(node.initializer))
      && ts.isVariableStatement(node.parent)
      && ts.isSourceFile(node.parent.parent)) {
      const key = declarationKey(relativePath, node.name.text);
      enclosingKeys.set(node.initializer, key);
      nextKey = key;
    }

    ts.forEachChild(node, (child) => bindEnclosing(child, nextKey));
  }

  bindEnclosing(sourceFile, null);

  /**
   * @param {ts.Node} node
   * @returns {string|null}
   */
  function findEnclosingKey(node) {
    let best = null;
    let bestSize = Number.POSITIVE_INFINITY;
    for (const [fn, key] of enclosingKeys) {
      if (fn.pos <= node.pos && node.end <= fn.end) {
        const size = fn.end - fn.pos;
        if (size < bestSize) {
          bestSize = size;
          best = key;
        }
      }
    }
    return best;
  }

  /**
   * @param {ts.Node} node
   */
  function handleCallLike(node) {
    const sourceKey = findEnclosingKey(node);
    if (!sourceKey) {
      return;
    }

    const signature = checker.getResolvedSignature(node);
    const declaration = signature?.declaration;
    const span = lineSpan(sourceFile, node);
    const evidence = { path: relativePath, ...span };

    if (!declaration) {
      if (!shouldSuppressUnresolved(node)) {
        ctx.addDiagnostic({
          severity: "Warning",
          code: "unresolved-call",
          message: "Could not resolve call target.",
          path: relativePath,
          line: span.startLine,
        });
      }
      return;
    }

    const declFile = declaration.getSourceFile().fileName;
    if (declFile.includes(`${path.sep}node_modules${path.sep}`)) {
      const match = declFile.match(/node_modules[/\\](@[^/\\]+[/\\][^/\\]+|[^/\\]+)/);
      const pkg = match ? match[1].replace(/\\/g, "/") : "unknown";
      const qualified = checker.getSymbolAtLocation(declaration.name ?? declaration)?.getName() ?? "member";
      ctx.addRelationship({
        sourceKey,
        type: "Calls",
        targetKey: externalPackageMemberKey(pkg, qualified),
        origin: "Deterministic",
        confidence: "High",
        evidence,
        extractionMethod: "typescript-checker",
      });
      return;
    }

    if (/[\\/]lib\.[^/\\]+\.d\.ts$/i.test(declFile)) {
      return;
    }

    const declRelative = toRelative(root, declFile);
    const targetKey = keyForDeclaration(checker, declaration, declRelative, root);
    if (!targetKey) {
      ctx.addDiagnostic({
        severity: "Warning",
        code: "unresolved-call",
        message: "Could not map resolved declaration to a symbol key.",
        path: relativePath,
        line: span.startLine,
      });
      return;
    }

    ctx.addRelationship({
      sourceKey,
      type: "Calls",
      targetKey,
      origin: "Deterministic",
      confidence: "High",
      evidence,
      extractionMethod: "typescript-checker",
    });
  }

  /**
   * @param {ts.Node} node
   */
  function shouldSuppressUnresolved(node) {
    let expr = node.expression;
    while (ts.isPropertyAccessExpression(expr)) {
      expr = expr.expression;
    }
    if (!ts.isIdentifier(expr)) {
      return false;
    }

    const symbol = checker.getSymbolAtLocation(expr);
    if (!symbol) {
      return false;
    }

    for (const declaration of symbol.declarations ?? []) {
      const specifier = moduleSpecifierForImportBinding(declaration);
      if (specifier !== null && ctx.unresolvedImports.has(`${relativePath}|${specifier}`)) {
        return true;
      }
    }

    return false;
  }

  /**
   * @param {ts.Node} declaration
   * @returns {string|null}
   */
  function moduleSpecifierForImportBinding(declaration) {
    if (ts.isImportSpecifier(declaration)) {
      const importDecl = declaration.parent.parent.parent;
      if (ts.isImportDeclaration(importDecl) && ts.isStringLiteral(importDecl.moduleSpecifier)) {
        return importDecl.moduleSpecifier.text;
      }
    } else if (ts.isNamespaceImport(declaration)) {
      const importDecl = declaration.parent.parent;
      if (ts.isImportDeclaration(importDecl) && ts.isStringLiteral(importDecl.moduleSpecifier)) {
        return importDecl.moduleSpecifier.text;
      }
    } else if (ts.isImportClause(declaration) && declaration.name) {
      const importDecl = declaration.parent;
      if (ts.isImportDeclaration(importDecl) && ts.isStringLiteral(importDecl.moduleSpecifier)) {
        return importDecl.moduleSpecifier.text;
      }
    }

    return null;
  }

  function visit(node) {
    if (ts.isCallExpression(node) || ts.isNewExpression(node)) {
      handleCallLike(node);
    }
    ts.forEachChild(node, visit);
  }

  visit(sourceFile);
}

/**
 * @param {import('typescript').TypeChecker} checker
 * @param {ts.Declaration} declaration
 * @param {string} declRelative
 * @param {string} root
 */
function keyForDeclaration(checker, declaration, declRelative, root) {
  if (ts.isSourceFile(declaration)) {
    return moduleKey(declRelative);
  }

  if (ts.isClassDeclaration(declaration) && declaration.name) {
    return declarationKey(declRelative, declaration.name.text);
  }

  if (ts.isConstructorDeclaration(declaration)) {
    const parent = declaration.parent;
    const className = parent && ts.isClassDeclaration(parent) && parent.name ? parent.name.text : "anonymous";
    return declarationKey(declRelative, `${className}#constructor`);
  }

  if (ts.isMethodDeclaration(declaration) || ts.isFunctionDeclaration(declaration) || ts.isPropertyDeclaration(declaration)) {
    const qualified = qualifiedNameForDeclaration(checker, declaration, declRelative);
    return declarationKey(declRelative, qualified);
  }

  if (ts.isVariableDeclaration(declaration) && ts.isIdentifier(declaration.name)) {
    return declarationKey(declRelative, declaration.name.text);
  }

  return null;
}
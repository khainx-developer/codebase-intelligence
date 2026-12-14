import ts from "typescript";
import {
  declarationKey,
  moduleKey,
  qualifiedNameForDeclaration,
} from "./keys.js";
import { collectExportedNames, exportStatus } from "./exports.js";
import { languageForPath } from "./paths.js";
import { lineSpan } from "./lines.js";

/**
 * @param {import('./programs.js').OwnedProgram} owned
 * @param {ts.SourceFile} sourceFile
 * @param {string} relativePath
 * @param {ReturnType<typeof import('./context.js').createContext>} ctx
 */
export function extractDeclarations(owned, sourceFile, relativePath, ctx) {
  const { checker } = owned;
  const language = languageForPath(relativePath);
  const modKey = moduleKey(relativePath);
  const modSpan = { path: relativePath, startLine: 1, endLine: sourceFile.getLineAndCharacterOfPosition(sourceFile.end).line + 1 };

  ctx.addSymbol({
    key: modKey,
    name: relativePath,
    qualifiedName: relativePath,
    kind: "Module",
    language,
    parentKey: null,
    signature: null,
    accessibility: null,
    evidence: modSpan,
    extractionMethod: "typescript-syntax",
  });

  const syntaxErrors = owned.program.getSyntacticDiagnostics(sourceFile);
  if (syntaxErrors.length > 0) {
    const first = syntaxErrors[0];
    const line = first.file
      ? first.file.getLineAndCharacterOfPosition(first.start ?? 0).line + 1
      : 1;
    ctx.addDiagnostic({
      severity: "Error",
      code: "syntax-error",
      message: ts.flattenDiagnosticMessageText(first.messageText, "\n"),
      path: relativePath,
      line,
    });
    return;
  }

  const exported = collectExportedNames(sourceFile);
  const isEsModule = ts.isExternalModule(sourceFile);

  /**
   * @param {ts.Node} node
   * @param {string|null} parentKey
   */
  function visit(node, parentKey) {
    if (ts.isFunctionDeclaration(node) && node.name) {
      emitFunction(node, parentKey ?? modKey);
      return;
    }

    if (ts.isClassDeclaration(node) && node.name) {
      emitClass(node, parentKey ?? modKey);
      return;
    }

    if (ts.isVariableStatement(node)) {
      for (const decl of node.declarationList.declarations) {
        if (ts.isIdentifier(decl.name) && decl.initializer && (ts.isArrowFunction(decl.initializer) || ts.isFunctionExpression(decl.initializer))) {
          emitConstFunction(node, decl.name.text, decl, decl.initializer, parentKey ?? modKey);
        }
      }
      return;
    }

    ts.forEachChild(node, (child) => visit(child, parentKey));
  }

  /**
   * @param {ts.FunctionDeclaration} node
   * @param {string} containerKey
   */
  function emitFunction(node, containerKey) {
    const qualified = qualifiedNameForDeclaration(checker, node, relativePath);
    const key = declarationKey(relativePath, qualified);
    const span = lineSpan(sourceFile, node);
    const localName = node.name?.text ?? qualified;
    ctx.addSymbol({
      key,
      name: localName,
      qualifiedName: qualified,
      kind: "Function",
      language,
      parentKey: containerKey,
      signature: checker.signatureToString(checker.getSignatureFromDeclaration(node) ?? undefined) ?? null,
      accessibility: exportStatus(node, localName, exported, isEsModule),
      evidence: { path: relativePath, ...span },
      extractionMethod: "typescript-checker",
    });
    ctx.addRelationship({
      sourceKey: containerKey,
      type: "Contains",
      targetKey: key,
      origin: "Deterministic",
      confidence: "High",
      evidence: { path: relativePath, ...span },
      extractionMethod: "typescript-syntax",
    });
  }

  /**
   * @param {ts.VariableStatement} statement
   * @param {string} name
   * @param {ts.VariableDeclaration} decl
   * @param {ts.ArrowFunction|ts.FunctionExpression} fn
   * @param {string} containerKey
   */
  function emitConstFunction(statement, name, decl, fn, containerKey) {
    const qualified = name;
    const key = declarationKey(relativePath, qualified);
    const span = lineSpan(sourceFile, decl);
    ctx.addSymbol({
      key,
      name,
      qualifiedName: qualified,
      kind: "Function",
      language,
      parentKey: containerKey,
      signature: checker.signatureToString(checker.getSignatureFromDeclaration(fn) ?? undefined) ?? null,
      accessibility: exportStatus(statement, name, exported, isEsModule),
      evidence: { path: relativePath, ...span },
      extractionMethod: "typescript-checker",
    });
    ctx.addRelationship({
      sourceKey: containerKey,
      type: "Contains",
      targetKey: key,
      origin: "Deterministic",
      confidence: "High",
      evidence: { path: relativePath, ...span },
      extractionMethod: "typescript-syntax",
    });
  }

  /**
   * @param {ts.ClassDeclaration} node
   * @param {string} containerKey
   */
  function emitClass(node, containerKey) {
    const className = node.name.text;
    const classKey = declarationKey(relativePath, className);
    const classSpan = lineSpan(sourceFile, node);
    ctx.addSymbol({
      key: classKey,
      name: className,
      qualifiedName: className,
      kind: "Class",
      language,
      parentKey: containerKey,
      signature: null,
      accessibility: exportStatus(node, className, exported, isEsModule),
      evidence: { path: relativePath, ...classSpan },
      extractionMethod: "typescript-checker",
    });
    ctx.addRelationship({
      sourceKey: containerKey,
      type: "Contains",
      targetKey: classKey,
      origin: "Deterministic",
      confidence: "High",
      evidence: { path: relativePath, ...classSpan },
      extractionMethod: "typescript-syntax",
    });

    for (const member of node.members) {
      if (ts.isConstructorDeclaration(member)) {
        const qualified = `${className}#constructor`;
        const key = declarationKey(relativePath, qualified);
        const span = lineSpan(sourceFile, member);
        ctx.addSymbol({
          key,
          name: "constructor",
          qualifiedName: qualified,
          kind: "Constructor",
          language,
          parentKey: classKey,
          signature: checker.signatureToString(checker.getSignatureFromDeclaration(member) ?? undefined) ?? null,
          accessibility: accessibilityOf(member),
          evidence: { path: relativePath, ...span },
          extractionMethod: "typescript-checker",
        });
        ctx.addRelationship({
          sourceKey: classKey,
          type: "Contains",
          targetKey: key,
          origin: "Deterministic",
          confidence: "High",
          evidence: { path: relativePath, ...span },
          extractionMethod: "typescript-syntax",
        });
      } else if (ts.isMethodDeclaration(member) && member.name) {
        const qualified = qualifiedNameForDeclaration(checker, member, relativePath);
        const key = declarationKey(relativePath, qualified);
        const span = lineSpan(sourceFile, member);
        ctx.addSymbol({
          key,
          name: member.name.getText(sourceFile),
          qualifiedName: qualified,
          kind: "Method",
          language,
          parentKey: classKey,
          signature: checker.signatureToString(checker.getSignatureFromDeclaration(member) ?? undefined) ?? null,
          accessibility: accessibilityOf(member),
          evidence: { path: relativePath, ...span },
          extractionMethod: "typescript-checker",
        });
        ctx.addRelationship({
          sourceKey: classKey,
          type: "Contains",
          targetKey: key,
          origin: "Deterministic",
          confidence: "High",
          evidence: { path: relativePath, ...span },
          extractionMethod: "typescript-syntax",
        });
      } else if (ts.isPropertyDeclaration(member) && member.name) {
        const qualified = qualifiedNameForDeclaration(checker, member, relativePath);
        const key = declarationKey(relativePath, qualified);
        const span = lineSpan(sourceFile, member);
        ctx.addSymbol({
          key,
          name: member.name.getText(sourceFile),
          qualifiedName: qualified,
          kind: "Property",
          language,
          parentKey: classKey,
          signature: null,
          accessibility: accessibilityOf(member),
          evidence: { path: relativePath, ...span },
          extractionMethod: "typescript-checker",
        });
        ctx.addRelationship({
          sourceKey: classKey,
          type: "Contains",
          targetKey: key,
          origin: "Deterministic",
          confidence: "High",
          evidence: { path: relativePath, ...span },
          extractionMethod: "typescript-syntax",
        });
      }
    }
  }

  for (const statement of sourceFile.statements) {
    visit(statement, modKey);
  }
}

/**
 * @param {ts.Node & { modifiers?: readonly ts.Modifier[] }} node
 */
function accessibilityOf(node) {
  for (const modifier of node.modifiers ?? []) {
    if (modifier.kind === ts.SyntaxKind.PublicKeyword) {
      return "public";
    }
    if (modifier.kind === ts.SyntaxKind.PrivateKeyword) {
      return "private";
    }
    if (modifier.kind === ts.SyntaxKind.ProtectedKeyword) {
      return "protected";
    }
  }
  return null;
}
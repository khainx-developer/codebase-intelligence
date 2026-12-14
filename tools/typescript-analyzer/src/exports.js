import ts from "typescript";

/**
 * @param {ts.SourceFile} sourceFile
 * @returns {Set<string>}
 */
export function collectExportedNames(sourceFile) {
  /** @type {Set<string>} */
  const names = new Set();
  if (!ts.isExternalModule(sourceFile)) {
    return names;
  }

  for (const statement of sourceFile.statements) {
    if (ts.isExportDeclaration(statement) && !statement.moduleSpecifier) {
      const clause = statement.exportClause;
      if (clause && ts.isNamedExports(clause)) {
        for (const element of clause.elements) {
          const local = element.propertyName ?? element.name;
          names.add(local.text);
        }
      }
    } else if (ts.isExportAssignment(statement) && ts.isIdentifier(statement.expression)) {
      names.add(statement.expression.text);
    }
  }

  return names;
}

/**
 * @param {ts.Node & { modifiers?: readonly ts.Modifier[] }} node
 * @param {string} localName
 * @param {Set<string>} exported
 * @param {boolean} isEsModule
 * @returns {"public"|"private"|null}
 */
export function exportStatus(node, localName, exported, isEsModule) {
  if (!isEsModule) {
    return null;
  }

  const hasExport = (node.modifiers ?? []).some((m) => m.kind === ts.SyntaxKind.ExportKeyword);
  if (hasExport || exported.has(localName)) {
    return "public";
  }

  return "private";
}
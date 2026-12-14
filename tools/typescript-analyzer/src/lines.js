import ts from "typescript";

/**
 * @param {ts.SourceFile} sourceFile
 * @param {ts.Node} node
 */
export function lineSpan(sourceFile, node) {
  const start = sourceFile.getLineAndCharacterOfPosition(node.getStart(sourceFile));
  const end = sourceFile.getLineAndCharacterOfPosition(node.getEnd());
  return { startLine: start.line + 1, endLine: end.line + 1 };
}
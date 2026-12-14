import { ANALYZER_VERSION } from "./version.js";

/**
 * @param {string} a
 * @param {string} b
 */
function compareOrdinal(a, b) {
  return a < b ? -1 : a > b ? 1 : 0;
}

/**
 * @param {ReturnType<typeof import('./context.js').createContext>} ctx
 */
export function buildDocument(ctx) {
  /** @type {import('./context.js').ExtractedSymbol[]} */
  const symbols = [...ctx.symbols.values()].sort((a, b) => compareOrdinal(a.key, b.key));

  const relationshipSeen = new Set();
  /** @type {import('./context.js').ExtractedRelationship[]} */
  const relationships = [];
  for (const relationship of ctx.relationships) {
    const id = `${relationship.sourceKey}\0${relationship.type}\0${relationship.targetKey}`;
    if (relationshipSeen.has(id)) {
      continue;
    }
    relationshipSeen.add(id);
    relationships.push(relationship);
  }

  relationships.sort((a, b) => {
    let c = compareOrdinal(a.sourceKey, b.sourceKey);
    if (c !== 0) {
      return c;
    }
    c = compareOrdinal(a.type, b.type);
    if (c !== 0) {
      return c;
    }
    c = compareOrdinal(a.targetKey, b.targetKey);
    if (c !== 0) {
      return c;
    }
    c = compareOrdinal(a.evidence.path, b.evidence.path);
    if (c !== 0) {
      return c;
    }
    return a.evidence.startLine - b.evidence.startLine;
  });

  const diagnostics = [...ctx.diagnostics].sort((a, b) => {
    let c = compareOrdinal(a.code, b.code);
    if (c !== 0) {
      return c;
    }
    c = compareOrdinal(a.path ?? "", b.path ?? "");
    if (c !== 0) {
      return c;
    }
    return (a.line ?? 0) - (b.line ?? 0);
  });

  return {
    schemaVersion: 1,
    analyzerVersion: ANALYZER_VERSION,
    symbols: symbols.map(serializeSymbol),
    relationships: relationships.map(serializeRelationship),
    diagnostics: diagnostics.map(serializeDiagnostic),
  };
}

/**
 * @param {import('./context.js').ExtractedSymbol} symbol
 */
function serializeSymbol(symbol) {
  return {
    key: symbol.key,
    name: symbol.name,
    qualifiedName: symbol.qualifiedName,
    kind: symbol.kind,
    language: symbol.language,
    parentKey: symbol.parentKey,
    signature: symbol.signature,
    accessibility: symbol.accessibility,
    evidence: {
      path: symbol.evidence.path,
      startLine: symbol.evidence.startLine,
      endLine: symbol.evidence.endLine,
    },
    extractionMethod: symbol.extractionMethod,
  };
}

/**
 * @param {import('./context.js').ExtractedRelationship} relationship
 */
function serializeRelationship(relationship) {
  return {
    sourceKey: relationship.sourceKey,
    type: relationship.type,
    targetKey: relationship.targetKey,
    origin: relationship.origin,
    confidence: relationship.confidence,
    evidence: {
      path: relationship.evidence.path,
      startLine: relationship.evidence.startLine,
      endLine: relationship.evidence.endLine,
    },
    extractionMethod: relationship.extractionMethod,
  };
}

/**
 * @param {import('./context.js').Diagnostic} diagnostic
 */
function serializeDiagnostic(diagnostic) {
  const output = {
    severity: diagnostic.severity,
    code: diagnostic.code,
    message: diagnostic.message,
    path: diagnostic.path ?? null,
  };
  if (diagnostic.line !== undefined) {
    output.line = diagnostic.line;
  }
  return output;
}

/**
 * @param {object} document
 */
export function serializeDocument(document) {
  return `${JSON.stringify(document)}\n`;
}
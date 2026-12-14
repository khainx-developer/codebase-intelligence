/**
 * @typedef {object} Evidence
 * @property {string} path
 * @property {number} startLine
 * @property {number} endLine
 */

/**
 * @typedef {object} ExtractedSymbol
 * @property {string} key
 * @property {string} name
 * @property {string} qualifiedName
 * @property {string} kind
 * @property {string} language
 * @property {string|null} parentKey
 * @property {string|null} signature
 * @property {string|null} accessibility
 * @property {Evidence} evidence
 * @property {string} extractionMethod
 */

/**
 * @typedef {object} ExtractedRelationship
 * @property {string} sourceKey
 * @property {string} type
 * @property {string} targetKey
 * @property {string} origin
 * @property {string} confidence
 * @property {Evidence} evidence
 * @property {string} extractionMethod
 */

/**
 * @typedef {object} Diagnostic
 * @property {string} severity
 * @property {string} code
 * @property {string} message
 * @property {string|null} [path]
 * @property {number} [line]
 */

export function createContext() {
  /** @type {Map<string, ExtractedSymbol>} */
  const symbols = new Map();
  /** @type {ExtractedRelationship[]} */
  const relationships = [];
  /** @type {Diagnostic[]} */
  const diagnostics = [];
  /** @type {Set<string>} */
  const unresolvedImports = new Set();

  return {
    symbols,
    relationships,
    diagnostics,
    unresolvedImports,
    addDiagnostic(diagnostic) {
      diagnostics.push(diagnostic);
    },
    addSymbol(symbol) {
      if (!symbols.has(symbol.key)) {
        symbols.set(symbol.key, symbol);
      }
    },
    addRelationship(relationship) {
      relationships.push(relationship);
    },
    containsSymbol(key) {
      return symbols.has(key);
    },
  };
}
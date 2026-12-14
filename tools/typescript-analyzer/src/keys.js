import ts from "typescript";

/** @typedef {import('typescript').Declaration} Declaration */

/**
 * @param {string} relativePath
 */
export function moduleKey(relativePath) {
  return `module:${relativePath}`;
}

/**
 * @param {string} relativePath
 * @param {string} qualified
 */
export function declarationKey(relativePath, qualified) {
  return `ts:${relativePath}#${qualified}`;
}

/**
 * @param {string} relativePath
 */
export function projectKey(relativePath) {
  return `project:${relativePath}`;
}

/**
 * @param {string} name
 */
export function packageKey(name) {
  return `npm:${name.toLowerCase()}`;
}

/**
 * @param {string} relativePathWithoutExtension
 */
export function moduleFileKey(relativePathWithoutExtension) {
  return `module-file:${relativePathWithoutExtension}`;
}

/**
 * @param {string} packageName
 * @param {string} qualified
 */
export function externalPackageMemberKey(packageName, qualified) {
  return `npm:${packageName.toLowerCase()}#${qualified}`;
}

/**
 * @param {string} name
 */
export function nodeBuiltinKey(name) {
  return `node-builtin:${name}`;
}

/**
 * @param {import('typescript').TypeChecker} checker
 * @param {Declaration} declaration
 * @param {string} relativePath
 */
export function qualifiedNameForDeclaration(checker, declaration, relativePath) {
  if (ts.isConstructorDeclaration(declaration)) {
    const parent = declaration.parent;
    const className = parent && ts.isClassDeclaration(parent) && parent.name ? parent.name.getText() : "anonymous";
    return `${className}#constructor`;
  }

  const symbol = checker.getSymbolAtLocation(declaration.name ?? declaration);
  const name = symbol?.getName() ?? (ts.isIdentifier(declaration.name) ? declaration.name.text : "anonymous");

  if (ts.isMethodDeclaration(declaration)) {
    const parent = declaration.parent;
    if (parent && ts.isClassDeclaration(parent)) {
      const className = parent.name ? parent.name.getText() : "anonymous";
      const isStatic = (declaration.modifiers ?? []).some((m) => m.kind === ts.SyntaxKind.StaticKeyword);
      return isStatic ? `${className}.${name}` : `${className}#${name}`;
    }
  }

  if (ts.isPropertyDeclaration(declaration)) {
    const parent = declaration.parent;
    if (parent && ts.isClassDeclaration(parent)) {
      const className = parent.name ? parent.name.getText() : "anonymous";
      const isStatic = (declaration.modifiers ?? []).some((m) => m.kind === ts.SyntaxKind.StaticKeyword);
      return isStatic ? `${className}.${name}` : `${className}#${name}`;
    }
  }

  if (ts.isClassDeclaration(declaration) && declaration.name) {
    return declaration.name.text;
  }

  return name;
}
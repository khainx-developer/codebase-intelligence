process.stdout.write(
  JSON.stringify({
    schemaVersion: 1,
    analyzerVersion: "stub",
    symbols: [
      {
        key: "module:x.ts",
        name: "x.ts",
        qualifiedName: "x.ts",
        kind: "Function",
        language: "TypeScript",
        parentKey: null,
        signature: null,
        accessibility: "exported",
        evidence: { path: "x.ts", startLine: 1, endLine: 1 },
        extractionMethod: "typescript-syntax",
      },
    ],
    relationships: [],
    diagnostics: [],
  }) + "\n",
);
process.stdout.write(
  JSON.stringify({
    schemaVersion: 1,
    analyzerVersion: "stub",
    symbols: [
      {
        key: "module:x.ts",
        name: "x.ts",
        qualifiedName: "x.ts",
        kind: "Module",
        language: "TypeScript",
        parentKey: null,
        signature: null,
        accessibility: null,
        evidence: { path: "x.ts", startLine: 2, endLine: 1 },
        extractionMethod: "typescript-syntax",
      },
    ],
    relationships: [],
    diagnostics: [],
  }) + "\n",
);
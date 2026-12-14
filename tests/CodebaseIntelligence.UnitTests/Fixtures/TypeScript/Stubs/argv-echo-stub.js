import fs from "node:fs";
import path from "node:path";

const rootPath = process.argv[2];
if (!rootPath) {
  process.exit(2);
}

fs.writeFileSync(path.join(rootPath, ".received-root.txt"), rootPath, "utf8");
process.stdout.write(
  JSON.stringify({
    schemaVersion: 1,
    analyzerVersion: "stub",
    symbols: [],
    relationships: [],
    diagnostics: [],
  }) + "\n",
);
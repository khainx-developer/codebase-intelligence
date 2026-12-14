import fs from "node:fs";
import path from "node:path";

const rootPath = process.argv[2];
if (!rootPath) {
  process.exit(2);
}

const pidFile = path.join(rootPath, ".analyzer-sleep.pid");
fs.writeFileSync(pidFile, String(process.pid), "utf8");
await new Promise((resolve) => setTimeout(resolve, 600_000));
import { spawn } from "node:child_process";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";
import test from "node:test";
import assert from "node:assert/strict";
import Ajv2020 from "ajv/dist/2020.js";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const toolRoot = path.join(__dirname, "..");
const cliPath = path.join(toolRoot, "src", "cli.js");
const schemaPath = path.join(toolRoot, "schema", "extraction.v1.schema.json");
const fixtureRoot = path.join(
  __dirname,
  "..",
  "..",
  "..",
  "tests",
  "CodebaseIntelligence.UnitTests",
  "Fixtures",
  "TypeScript",
  "Sample",
);

/**
 * @param {string} root
 */
function runCli(root) {
  return new Promise((resolve, reject) => {
    const child = spawn(process.execPath, [cliPath, root], {
      stdio: ["ignore", "pipe", "pipe"],
    });
    /** @type {Buffer[]} */
    const chunks = [];
  child.stderr.on("data", (chunk) => reject(new Error(chunk.toString())));
    child.stdout.on("data", (chunk) => chunks.push(chunk));
    child.on("error", reject);
    child.on("close", (code) => {
      if (code !== 0) {
        reject(new Error(`exit ${code}`));
        return;
      }
      resolve(Buffer.concat(chunks));
    });
  });
}

test("Output is byte-identical across runs", async () => {
  const first = await runCli(fixtureRoot);
  const second = await runCli(fixtureRoot);
  assert.equal(first.compare(second), 0);
});

test("Output matches the schema", async () => {
  const stdout = await runCli(fixtureRoot);
  const document = JSON.parse(stdout.toString("utf8"));
  const schema = JSON.parse(fs.readFileSync(schemaPath, "utf8"));
  const ajv = new Ajv2020({ allErrors: true, strict: true });
  const validate = ajv.compile(schema);
  assert.equal(validate(document), true, ajv.errorsText(validate.errors));
});

test("Node below 22 is rejected", async () => {
  const { checkNodeVersionString } = await import("../src/version.js");
  const result = checkNodeVersionString("21.9.0");
  assert.equal(result.ok, false);
});

test("Output is in ordinal order", async () => {
  const stdout = await runCli(fixtureRoot);
  const document = JSON.parse(stdout.toString("utf8"));
  const moduleKeys = document.symbols
    .filter((s) => s.kind === "Module" && s.key.startsWith("module:case-order/"))
    .map((s) => s.key);
  assert.deepEqual(moduleKeys, ["module:case-order/B.ts", "module:case-order/a.ts"]);
});

test("Schema accessibility enum", async () => {
  const stdout = await runCli(fixtureRoot);
  const document = JSON.parse(stdout.toString("utf8"));
  const schema = JSON.parse(fs.readFileSync(schemaPath, "utf8"));
  const ajv = new Ajv2020({ allErrors: true, strict: true });
  const validate = ajv.compile(schema);
  assert.equal(validate(document), true, ajv.errorsText(validate.errors));
  const invalid = {
    ...document,
    symbols: [
      {
        ...document.symbols[0],
        accessibility: "exported",
      },
    ],
  };
  assert.equal(validate(invalid), false);
});

test("Schema rejects lowercase enum names", async () => {
  const stdout = await runCli(fixtureRoot);
  const document = JSON.parse(stdout.toString("utf8"));
  const schema = JSON.parse(fs.readFileSync(schemaPath, "utf8"));
  const ajv = new Ajv2020({ allErrors: true, strict: true });
  const validate = ajv.compile(schema);
  const invalid = {
    ...document,
    symbols: [
      {
        ...document.symbols[0],
        kind: "function",
      },
    ],
  };
  assert.equal(validate(invalid), false);
});
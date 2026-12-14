import test from "node:test";
import assert from "node:assert/strict";
import {
  externalPackageMemberKey,
  packageKey,
  projectKey,
} from "../src/keys.js";

test("package key functions", () => {
  assert.equal(packageKey("Lodash"), "npm:lodash");
  assert.equal(packageKey("@Scope/Name"), "npm:@scope/name");
  assert.equal(externalPackageMemberKey("Lodash", "map"), "npm:lodash#map");
  assert.equal(projectKey("package.json"), "project:package.json");
});
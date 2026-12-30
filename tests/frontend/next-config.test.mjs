import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "../../src/frontend/neg-web/node_modules/typescript/lib/typescript.js";

process.env.NEG_API_ORIGIN = "https://apineg.momken.com";

const source = await readFile(
  new URL("../../src/frontend/neg-web/next.config.ts", import.meta.url),
  "utf8",
);
const compiled = ts.transpileModule(source, {
  compilerOptions: {
    module: ts.ModuleKind.ESNext,
    target: ts.ScriptTarget.ES2022,
  },
}).outputText;
const moduleUrl = `data:text/javascript;base64,${Buffer.from(compiled).toString("base64")}`;
const { default: config } = await import(moduleUrl);

test("proxies browser API requests to the configured API origin", async () => {
  assert.deepEqual(await config.rewrites(), [
    {
      source: "/api/:path*",
      destination: "https://apineg.momken.com/api/:path*",
    },
  ]);
});

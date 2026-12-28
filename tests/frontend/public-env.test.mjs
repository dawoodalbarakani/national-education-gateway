import assert from "node:assert/strict";
import test from "node:test";

import { createPublicEnvironment } from "../../src/frontend/neg-web/src/config/public-env.mjs";

test("uses a stable default application name when no value is configured", () => {
  assert.deepEqual(createPublicEnvironment({}), {
    appName: "National Education Gateway",
  });
});

test("trims the configured application name", () => {
  assert.deepEqual(createPublicEnvironment({ NEXT_PUBLIC_APP_NAME: "  NEG Yemen  " }), {
    appName: "NEG Yemen",
  });
});

test("rejects an explicitly configured blank application name", () => {
  assert.throws(
    () => createPublicEnvironment({ NEXT_PUBLIC_APP_NAME: "   " }),
    /NEXT_PUBLIC_APP_NAME must not be empty/,
  );
});

test("rejects application names longer than 100 characters", () => {
  assert.throws(
    () => createPublicEnvironment({ NEXT_PUBLIC_APP_NAME: "N".repeat(101) }),
    /NEXT_PUBLIC_APP_NAME must be 100 characters or fewer/,
  );
});

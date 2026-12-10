// SPDX-License-Identifier: MIT
import { readFileSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

describe("package dependencies", () => {
  it("does not depend on form-runtime, so PCF controls can use the client", () => {
    const manifest = JSON.parse(
      readFileSync(join(import.meta.dirname, "..", "package.json"), "utf8"),
    ) as Record<string, Record<string, string> | undefined>;
    const names = ["dependencies", "peerDependencies", "devDependencies"].flatMap((field) =>
      Object.keys(manifest[field] ?? {}),
    );
    expect(names).not.toContain("@d365tools/form-runtime");
    expect(names).toContain("@d365tools/logging");
  });
});

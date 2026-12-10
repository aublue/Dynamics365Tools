// SPDX-License-Identifier: MIT
import { readFileSync, rmSync } from "node:fs";
import { join } from "node:path";
import { parseResx } from "@d365tools/pcf-fake";
import { createPcfConfig } from "@d365tools/webresource-build";
import { describe, expect, it } from "vitest";
import webpack from "webpack";
import createConfig from "../webpack.config.ts";
import { characterCounterMessages } from "../CharacterCounter/messages.ts";

const root = join(import.meta.dirname, "..");
const control = join(root, "CharacterCounter");
const manifest = readFileSync(join(control, "ControlManifest.Input.xml"), "utf8");

function names(pattern: RegExp, text: string): string[] {
  return [...text.matchAll(pattern)].map((match) => match[1] ?? "");
}

describe("manifest", () => {
  it("declares exactly the properties of the hand-written IInputs and IOutputs", () => {
    const types = readFileSync(join(control, "generated", "ManifestTypes.d.ts"), "utf8");
    const inputs = /interface IInputs \{([^}]*)\}/.exec(types)?.[1] ?? "";
    const outputs = /interface IOutputs \{([^}]*)\}/.exec(types)?.[1] ?? "";
    expect(names(/<property\s+name="([^"]+)"/g, manifest)).toEqual(
      names(/^\s*(\w+)\??:/gm, inputs),
    );
    const bound = [...manifest.matchAll(/<property\s+name="([^"]+)"[^>]*usage="bound"/g)].map(
      (match) => match[1],
    );
    expect(names(/^\s*(\w+)\??:/gm, outputs)).toEqual(bound);
  });

  it("references only label keys that every resx file defines", () => {
    const keys = names(/-key="([^"]+)"/g, manifest);
    expect(keys.length).toBeGreaterThan(0);
    for (const language of ["1033", "1031"]) {
      const resx = parseResx(
        readFileSync(join(control, "strings", `CharacterCounter.${language}.resx`), "utf8"),
      );
      expect(Object.keys(resx).sort()).toEqual([...new Set(keys)].sort());
      expect(manifest).toContain(`strings/CharacterCounter.${language}.resx`);
    }
  });
});

describe("webpack configuration", () => {
  it("builds the controls of this folder for the mode on the command line", () => {
    const production = createConfig(undefined, { mode: "production" });
    const development = createConfig(undefined, { mode: "development" });
    const unspecified = createConfig(undefined, {});
    expect(Object.keys(production.entry as object)).toEqual(["CharacterCounter/bundle"]);
    expect([production.mode, development.mode, unspecified.mode]).toEqual([
      "production",
      "development",
      "production",
    ]);
    expect(development.devtool).toBe("source-map");
    expect((production.output as { path: string }).path).toBe(join(root, "dist"));
  });
});

describe("messages", () => {
  it("are translated into every supported language", () => {
    for (const entry of characterCounterMessages) {
      expect(Object.keys(entry.texts).sort()).toEqual(["de", "en"]);
    }
  });
});

describe("build", () => {
  it("bundles the control into one file that registers it", async () => {
    const out = join(root, "dist-test");
    const config = { ...createPcfConfig({ root, mode: "production", outputFolder: "dist-test" }) };
    try {
      const stats = await new Promise<webpack.Stats | undefined>((resolve, reject) => {
        webpack(config, (error, result) => {
          if (error === null) {
            resolve(result);
          } else {
            reject(error);
          }
        });
      });
      expect(stats?.hasErrors()).toBe(false);
      const bundle = readFileSync(join(out, "CharacterCounter", "bundle.js"), "utf8");
      expect(bundle).toContain('registerControl?.("Acme.CharacterCounter"');
      expect(bundle).not.toContain("\n");
    } finally {
      rmSync(out, { recursive: true, force: true });
    }
  });
});

// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import type { Compilation } from "webpack";
import { collectFormAssets } from "../src/form-assets.ts";
import { describeForm } from "../src/naming.ts";

const account = describeForm("forms/account/Main.entry.ts", "acme");
const contact = describeForm("forms/contact/Quick.entry.ts", "acme");

function entrypoint(files: string[], modules: unknown[]): unknown {
  return { getEntrypointChunk: () => ({ files: new Set(files), modules }) };
}

/** The part of a webpack compilation that `collectFormAssets` reads. */
function compilation(entries: Record<string, unknown>, sizes: Record<string, number>): Compilation {
  return {
    entrypoints: new Map(Object.entries(entries)),
    getAsset: (name: string) =>
      name in sizes ? { source: { size: () => sizes[name] } } : undefined,
    chunkGraph: { getChunkModulesIterable: (chunk: { modules: unknown[] }) => chunk.modules },
  } as unknown as Compilation;
}

describe("collectFormAssets", () => {
  it("returns the forms sorted, with size and bundled files", () => {
    const forms = new Map([
      [contact.entryName, contact],
      [account.entryName, account],
    ]);
    const built = compilation(
      {
        [contact.entryName]: entrypoint(["c.js"], [{ resource: "/p/Quick.script.ts" }]),
        [account.entryName]: entrypoint(
          ["a.css", "a.js.map", "a.js"],
          [{ resource: "/p/Main.script.ts?inline" }],
        ),
      },
      { "a.css": 1, "a.js.map": 2, "a.js": 10, "c.js": 20 },
    );

    expect(collectFormAssets(built, forms)).toEqual([
      { form: account, sizeBytes: 10, resources: ["/p/Main.script.ts"] },
      { form: contact, sizeBytes: 20, resources: ["/p/Quick.script.ts"] },
    ]);
  });

  it("skips entry points that are not forms and entries without a script file", () => {
    const forms = new Map([
      [account.entryName, account],
      [contact.entryName, contact],
    ]);
    const built = compilation(
      {
        other: entrypoint(["o.js"], []),
        [account.entryName]: entrypoint(["a.css"], []),
        [contact.entryName]: entrypoint(["c.js"], []),
      },
      { "o.js": 1, "c.js": 2 },
    );

    expect(collectFormAssets(built, forms).map((asset) => asset.form)).toEqual([contact]);
  });

  it("uses the first existing script asset of the entry", () => {
    const forms = new Map([[account.entryName, account]]);
    const built = compilation(
      { [account.entryName]: entrypoint(["missing.js", "a.js"], []) },
      { "a.js": 7 },
    );

    expect(collectFormAssets(built, forms).map((asset) => asset.sizeBytes)).toEqual([7]);
  });

  it("skips a file that is not in the compilation assets", () => {
    const forms = new Map([[account.entryName, account]]);
    const built = compilation({ [account.entryName]: entrypoint(["a.js"], []) }, {});

    expect(collectFormAssets(built, forms)).toEqual([]);
  });
});

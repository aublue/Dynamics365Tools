// SPDX-License-Identifier: MIT
import { afterAll, describe, expect, it } from "vitest";
import { readdirSync } from "node:fs";
import { join } from "node:path";
import { runInNewContext } from "node:vm";
import {
  PCF_ENTRY,
  PCF_MANIFEST,
  createPcfConfig,
  describeControl,
  discoverControls,
  registrationSnippet,
} from "../src/index.ts";
import { build, createProject, errorMessages, read, removeProjects } from "./helpers.ts";

afterAll(removeProjects);

function manifest(namespace: string, ctor: string): string {
  return `<?xml version="1.0"?>\n<manifest>\n  <control namespace="${namespace}" constructor="${ctor}" version="1.0.0" display-name-key="x" control-type="standard" />\n</manifest>\n`;
}

const CONTROL_SOURCE = `
export class Counter {
  readonly label: string;
  constructor() { this.label = "counter"; }
}
`;

function project(extra: Readonly<Record<string, string>> = {}): string {
  return createProject({
    [`CounterControl/${PCF_MANIFEST}`]: manifest("Acme", "Counter"),
    [`CounterControl/${PCF_ENTRY}`]: CONTROL_SOURCE,
    ...extra,
  });
}

describe("describeControl", () => {
  it("reads namespace and constructor in any attribute order", () => {
    expect(
      describeControl("F", '<control version="1" constructor="Ctor" namespace="Ns.Sub"/>'),
    ).toEqual({
      folder: "F",
      namespace: "Ns.Sub",
      constructor: "Ctor",
      name: "Ns.Sub.Ctor",
      library: "pcf_tools_Ns_Sub_Ctor",
    });
  });

  it("does not take attributes of other elements or with a similar name", () => {
    expect(() =>
      describeControl(
        "F",
        '<manifest namespace="X" constructor="Y"><control mynamespace="N" myconstructor="C"/></manifest>',
      ),
    ).toThrow("F/ControlManifest.Input.xml has no <control> with namespace and constructor.");
  });

  it("rejects a manifest without the attributes", () => {
    const message = /has no <control> with namespace and constructor/;
    expect(() => describeControl("F", "<manifest/>")).toThrow(message);
    expect(() => describeControl("F", '<control namespace="A"/>')).toThrow(message);
    expect(() => describeControl("F", '<control constructor="A"/>')).toThrow(message);
    expect(() => describeControl("F", '<control namespace="" constructor="A"/>')).toThrow(message);
    expect(() => describeControl("F", '<control namespace="A" constructor=""/>')).toThrow(message);
  });
});

describe("discoverControls", () => {
  it("finds the controls sorted by folder and ignores deeper manifests", () => {
    const root = createProject({
      [`B/${PCF_MANIFEST}`]: manifest("Acme", "B"),
      [`A/${PCF_MANIFEST}`]: manifest("Acme", "A"),
      [`A/nested/${PCF_MANIFEST}`]: manifest("Acme", "Nested"),
    });
    expect(discoverControls(root).map((control) => control.name)).toEqual(["Acme.A", "Acme.B"]);
  });

  it("finds nothing in a project without controls", () => {
    expect(discoverControls(createProject({}))).toEqual([]);
  });
});

describe("registrationSnippet", () => {
  it("registers the exported class under the manifest name", () => {
    const control = describeControl("F", manifest("Acme", "Counter"));
    expect(registrationSnippet(control)).toBe(
      '\n;(function(g){var c=g.ComponentFramework;if(c&&c.registerControl){c.registerControl("Acme.Counter",pcf_tools_Acme_Counter.Counter);}else{var o=g;for(var p of ["Acme"]){o[p]=o[p]||{};o=o[p];}o["Counter"]=pcf_tools_Acme_Counter.Counter;}})(globalThis);',
    );
  });
});

describe("createPcfConfig", () => {
  it("configures one unhashed entry per control", () => {
    const root = project();
    const config = createPcfConfig({ root, mode: "production" });
    expect(config.name).toBe("pcf");
    expect(config.target).toEqual(["web", "es2022"]);
    expect(config.module?.parser).toEqual({ javascript: { dynamicImportMode: "eager" } });
    expect(config.mode).toBe("production");
    expect(config.devtool).toBe(false);
    expect(config.optimization).toMatchObject({
      splitChunks: false,
      runtimeChunk: false,
      minimize: true,
      moduleIds: "deterministic",
      chunkIds: "deterministic",
    });
    expect(config.output).toMatchObject({
      path: join(root, "dist"),
      filename: "[name].js",
      globalObject: "globalThis",
      clean: true,
    });
    expect(config.entry).toEqual({
      "CounterControl/bundle": {
        import: join(root, "CounterControl", PCF_ENTRY),
        library: { name: "pcf_tools_Acme_Counter", type: "var" },
      },
    });
    const rule = config.module?.rules?.[0] as { test: RegExp };
    expect(rule.test.test("index.ts")).toBe(true);
    expect(rule.test.test("index.tsx")).toBe(false);
    expect(rule.test.test("index.ts.map")).toBe(false);
  });

  it("uses source maps and no minification in development and honors the output folder", () => {
    const config = createPcfConfig({ root: project(), mode: "development", outputFolder: "out" });
    expect(config.devtool).toBe("source-map");
    expect(config.optimization).toMatchObject({ minimize: false });
    expect(config.mode).toBe("development");
    expect((config.output as { path: string }).path.endsWith("/out")).toBe(true);
  });
});

describe("build", () => {
  it("emits bundle.js that registers the control with the platform", async () => {
    const root = project({
      [`Other/${PCF_MANIFEST}`]: manifest("Acme", "Other"),
      [`Other/${PCF_ENTRY}`]: "export class Other {}\n",
    });
    const stats = await build(createPcfConfig({ root, mode: "production" }));
    expect(errorMessages(stats)).toEqual([]);

    const registered: [string, new () => { label: string }][] = [];
    const sandbox = {
      ComponentFramework: {
        registerControl: (name: string, ctor: new () => { label: string }) => {
          registered.push([name, ctor]);
        },
      },
    };
    runInNewContext(read(root, "dist", "CounterControl", "bundle.js"), sandbox);
    expect(registered.map(([name]) => name)).toEqual(["Acme.Counter"]);
    const control = registered[0]?.[1];
    expect(control?.name).toBe("Counter");
    expect(new (control ?? Object)()).toMatchObject({ label: "counter" });

    const other = read(root, "dist", "Other", "bundle.js");
    expect(other).toContain('registerControl("Acme.Other"');
    expect(other).not.toContain("Acme.Counter");
  });

  it("leaves no comments, license files or other files next to the bundle", async () => {
    const root = project({
      [`CounterControl/${PCF_ENTRY}`]: `/*! license banner */\n// line comment\n${CONTROL_SOURCE}`,
    });
    await build(createPcfConfig({ root, mode: "production" }));
    const code = read(root, "dist", "CounterControl", "bundle.js");
    expect(code).not.toContain("license banner");
    expect(code).not.toContain("line comment");
    expect(readdirSync(join(root, "dist", "CounterControl"))).toEqual(["bundle.js"]);
  });

  it("falls back to the namespace on the global object without registerControl", async () => {
    const root = project({
      [`Deep/${PCF_MANIFEST}`]: manifest("Acme.Sub.Area", "Deep"),
      [`Deep/${PCF_ENTRY}`]: "export class Deep { readonly label = 'deep'; }\n",
    });
    await build(createPcfConfig({ root, mode: "production" }));
    for (const platform of [{}, { ComponentFramework: {} }]) {
      const sandbox: Record<string, unknown> = { ...platform, Acme: { keep: 1 } };
      runInNewContext(read(root, "dist", "Deep", "bundle.js"), sandbox);
      const area = (sandbox["Acme"] as Record<string, Record<string, Record<string, unknown>>>)[
        "Sub"
      ]?.["Area"];
      expect(new (area?.["Deep"] as new () => object)()).toMatchObject({ label: "deep" });
      expect(sandbox["Acme"]).toMatchObject({ keep: 1 });
    }
  });

  it("runs outside the platform without failing", async () => {
    const root = project();
    await build(createPcfConfig({ root, mode: "development" }));
    const code = read(root, "dist", "CounterControl", "bundle.js");
    expect(() => {
      runInNewContext(code, {});
    }).not.toThrow();
  });
});

// SPDX-License-Identifier: MIT
import { existsSync, mkdirSync, readFileSync, readdirSync, statSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { createFormContext, installXrm } from "@d365tools/xrm-fake";
import { afterAll, describe, expect, it } from "vitest";
import {
  DEFAULT_BUDGET_BYTES,
  SUMMARY_FILE,
  createWebResourceConfig,
  type RegistrationSummary,
  type WebResourceConfigOptions,
} from "../src/index.ts";
import {
  accountProject,
  build,
  createProject,
  errorMessages,
  load,
  read,
  removeProjects,
} from "./helpers.ts";

afterAll(removeProjects);

const FORM = "acme_/forms/account/AccountMainForm";

function options(
  root: string,
  extra: Partial<WebResourceConfigOptions> = {},
): WebResourceConfigOptions {
  return {
    root,
    publisherPrefix: "acme",
    solutionFolder: "out",
    mode: "production",
    ...extra,
  };
}

function files(directory: string): string[] {
  return readdirSync(directory, { recursive: true, withFileTypes: true })
    .filter((entry) => entry.isFile())
    .map((entry) => join(entry.parentPath, entry.name).slice(directory.length + 1))
    .sort();
}

function summary(root: string, folder = "out"): RegistrationSummary {
  return JSON.parse(read(root, folder, SUMMARY_FILE)) as RegistrationSummary;
}

describe("configuration", () => {
  it("compiles only files ending in .ts with the TypeScript loader", () => {
    const config = createWebResourceConfig(options(accountProject()));
    const rule = config.module?.rules?.[0] as { test: RegExp };

    expect(rule.test.test("forms/Main.entry.ts")).toBe(true);
    expect(rule.test.test("forms/Main.tsx")).toBe(false);
    expect(rule.test.test("forms/Main.ts.map")).toBe(false);
    expect(rule.test.test("forms/Maints")).toBe(false);
  });

  it("exposes the 40 KB default budget", () => {
    expect(DEFAULT_BUDGET_BYTES).toBe(40960);
  });

  it("builds one self-contained, unhashed file per form without chunks", () => {
    const root = accountProject();
    const config = createWebResourceConfig(options(root));

    expect(config.optimization).toMatchObject({
      splitChunks: false,
      runtimeChunk: false,
      minimize: true,
      moduleIds: "deterministic",
      chunkIds: "deterministic",
    });
    expect(config.output).toMatchObject({ filename: "[name].js", globalObject: "globalThis" });
    expect(config.devtool).toBe(false);
    expect(config.mode).toBe("production");
    expect(Object.keys(config.entry as object)).toEqual([FORM]);
  });

  it("uses source maps and no minification in development", () => {
    const config = createWebResourceConfig(options(accountProject(), { mode: "development" }));

    expect(config.devtool).toBe("source-map");
    expect(config.optimization).toMatchObject({ minimize: false });
    expect(config.mode).toBe("development");
  });

  it("rejects an invalid publisher prefix", () => {
    expect(() =>
      createWebResourceConfig(options(accountProject(), { publisherPrefix: "A" })),
    ).toThrow(/Invalid publisher prefix/);
  });
});

describe("production build", () => {
  it("emits the web resource and the registration summary, nothing else", async () => {
    const root = accountProject();

    const stats = await build(createWebResourceConfig(options(root)));

    expect(errorMessages(stats)).toEqual([]);
    expect(files(join(root, "out"))).toEqual([`${FORM}.js`, SUMMARY_FILE].sort());
  });

  it("minifies and leaves no comments or extracted license files", async () => {
    const root = accountProject();

    await build(createWebResourceConfig(options(root)));

    const code = read(root, "out", `${FORM}.js`);
    expect(code).not.toContain("temporaryGreetingText");
    expect(code).not.toContain("license banner");
    expect(code).not.toContain("line comment");
    expect(code).not.toContain("\n");
  });

  it("builds identical bytes every time", async () => {
    const root = accountProject({
      "forms/contact/QuickCreate.entry.ts": "export const onLoad = (): number => 1;\n",
    });

    await build(createWebResourceConfig(options(root, { solutionFolder: "one" })));
    await build(createWebResourceConfig(options(root, { solutionFolder: "two" })));
    await build(createWebResourceConfig(options(root, { solutionFolder: "one" })));

    const first = files(join(root, "one"));
    expect(first).toEqual(files(join(root, "two")));
    expect(first).toHaveLength(3);
    for (const file of first) {
      const content = readFileSync(join(root, "one", file));
      expect(content.equals(readFileSync(join(root, "two", file)))).toBe(true);
    }
  });

  it("registers the namespace and keeps class names", async () => {
    const root = accountProject();
    await build(createWebResourceConfig(options(root)));

    const global = load(read(root, "out", `${FORM}.js`));

    const forms = (global["acme"] as { forms: { account: Record<string, { onLoad: unknown }> } })
      .forms;
    expect(typeof forms.account["AccountMainForm"]?.onLoad).toBe("function");
  });

  it("lets two forms of one table share the namespace", async () => {
    const root = accountProject({
      "forms/account/AccountQuickForm.entry.ts": "export const onLoad = (): string => 'quick';\n",
    });
    await build(createWebResourceConfig(options(root)));

    const main = load(read(root, "out", `${FORM}.js`));
    const sandbox = { acme: main["acme"] };
    const quick = read(root, "out", "acme_/forms/account/AccountQuickForm.js");
    const { runInNewContext } = await import("node:vm");
    runInNewContext(quick, sandbox);

    const account = (sandbox.acme as { forms: { account: Record<string, unknown> } }).forms.account;
    expect(Object.keys(account).sort()).toEqual(["AccountMainForm", "AccountQuickForm"]);
  });

  it("calls onLoad of the built file against the Xrm fake", async () => {
    const root = accountProject();
    await build(createWebResourceConfig(options(root)));
    const global = load(read(root, "out", `${FORM}.js`));
    const onLoad = (
      global["acme"] as {
        forms: { account: { AccountMainForm: { onLoad: (context: unknown) => unknown } } };
      }
    ).forms.account.AccountMainForm.onLoad;
    const installation = installXrm();
    try {
      const form = createFormContext({
        entityName: "account",
        attributes: { name: { type: "string", value: "Contoso" } },
      });
      let result: unknown;

      await form.triggerLoad({
        handlers: [
          (context) => {
            result = onLoad(context);
          },
        ],
      });

      expect(result).toBe("Marker");
      expect(form.data.entity.attributes.get("name")?.getValue()).toBe("hello built");
    } finally {
      installation.uninstall();
    }
  });

  it("lists forms, function names, scripts and sizes in a stable order", async () => {
    const root = accountProject({
      "forms/contact/QuickCreate.entry.ts": "export const onLoad = (): number => 1;\n",
      "forms/account/AccountHelper.script.ts": "export const helper = 1;\n",
    });

    await build(createWebResourceConfig(options(root)));

    const sizeOf = (name: string): number => statSync(join(root, "out", name)).size;
    expect(summary(root)).toEqual({
      version: 1,
      forms: [
        {
          webResourceName: `${FORM}.js`,
          functionName: "acme.forms.account.AccountMainForm.onLoad",
          scripts: ["forms/account/Greeting.script.ts"],
          sizeBytes: sizeOf(`${FORM}.js`),
        },
        {
          webResourceName: "acme_/forms/contact/QuickCreate.js",
          functionName: "acme.forms.contact.QuickCreate.onLoad",
          scripts: [],
          sizeBytes: sizeOf("acme_/forms/contact/QuickCreate.js"),
        },
      ],
    });
  });

  it("removes stale web resources of the prefix but keeps other files", async () => {
    const root = accountProject();
    mkdirSync(join(root, "out/acme_/forms/account"), { recursive: true });
    mkdirSync(join(root, "out/other_"), { recursive: true });
    writeFileSync(join(root, "out/acme_/forms/account/Old.js"), "old");
    writeFileSync(join(root, "out/other_/Keep.js"), "keep");

    await build(createWebResourceConfig(options(root)));

    expect(existsSync(join(root, "out/acme_/forms/account/Old.js"))).toBe(false);
    expect(existsSync(join(root, "out/other_/Keep.js"))).toBe(true);
  });

  it("inlines dynamic imports instead of loading chunks", async () => {
    const root = createProject({
      "forms/account/Lazy.entry.ts":
        "export const onLoad = (): Promise<unknown> => import('./Late.script.ts');\n",
      "forms/account/Late.script.ts": "export const late = 1;\n",
    });

    const stats = await build(createWebResourceConfig(options(root)));

    expect(errorMessages(stats)).toEqual([]);
    expect(files(join(root, "out"))).toEqual(["acme_/forms/account/Lazy.js", SUMMARY_FILE]);
  });
});

describe("size budget", () => {
  it("fails the build when a web resource is over the budget", async () => {
    const root = accountProject();

    const stats = await build(createWebResourceConfig(options(root, { budgetBytes: 10 })));

    expect(stats.hasErrors()).toBe(true);
    expect(errorMessages(stats)[0]).toMatch(
      /^Web resource acme_\/forms\/account\/AccountMainForm\.js is \d+ bytes, over the budget of 10 bytes\.$/,
    );
  });

  it("accepts exactly the budget and fails one byte less", async () => {
    const root = accountProject();
    await build(createWebResourceConfig(options(root)));
    const size = summary(root).forms[0]?.sizeBytes ?? 0;

    const exact = await build(createWebResourceConfig(options(root, { budgetBytes: size })));
    const tooSmall = await build(createWebResourceConfig(options(root, { budgetBytes: size - 1 })));

    expect(exact.hasErrors()).toBe(false);
    expect(tooSmall.hasErrors()).toBe(true);
  });

  it("applies the default budget of 40 KB", async () => {
    const payload = JSON.stringify("x".repeat(20_000));
    const big = JSON.stringify("y".repeat(41_000));
    const within = createProject({
      "forms/account/Main.entry.ts": `export const onLoad = (): string => ${payload};\n`,
    });
    const over = createProject({
      "forms/account/Main.entry.ts": `export const onLoad = (): string => ${big};\n`,
    });

    const small = await build(createWebResourceConfig(options(within)));
    const large = await build(createWebResourceConfig(options(over)));

    expect(small.hasErrors()).toBe(false);
    expect(large.hasErrors()).toBe(true);
  });
});

describe("development build", () => {
  it("emits source maps next to the files and does not enforce the budget", async () => {
    const root = accountProject();

    const stats = await build(
      createWebResourceConfig(options(root, { mode: "development", budgetBytes: 1 })),
    );

    expect(errorMessages(stats)).toEqual([]);
    expect(files(join(root, "out"))).toEqual([`${FORM}.js`, `${FORM}.js.map`, SUMMARY_FILE].sort());
    expect(summary(root).forms[0]?.scripts).toEqual(["forms/account/Greeting.script.ts"]);
  });

  it("does not emit source maps in production", async () => {
    const root = accountProject();

    await build(createWebResourceConfig(options(root)));

    expect(files(join(root, "out")).some((file) => file.endsWith(".map"))).toBe(false);
  });
});

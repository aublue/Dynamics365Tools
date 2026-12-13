// SPDX-License-Identifier: AGPL-3.0-only
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { afterEach, beforeEach, describe, expect, it } from "vitest";
import {
  COVERAGE_JSON,
  COVERAGE_MARKDOWN,
  checkClientApiCoverage,
  checkReferences,
  clientApiCoverageStep,
  fakeMemberOf,
  loadCoverage,
  probeOf,
  renderCoverage,
  symbolOf,
  testLabel,
  validateCoverage,
  writeClientApiCoverage,
  type CoverageDocument,
  type CoverageMember,
  type CoverageNamespace,
} from "../src/client-api-coverage.ts";
import { buildPipeline } from "../src/pipelines.ts";

const repoRoot = new URL("../../..", import.meta.url).pathname;

const member = (overrides: Partial<CoverageMember> = {}): CoverageMember => ({
  name: "getValue",
  kind: "method",
  onPrem91: "yes",
  runtime: "no",
  fake: "yes",
  tests: [],
  ...overrides,
});

const namespace = (
  members: readonly CoverageMember[],
  overrides: Partial<Record<keyof CoverageNamespace, unknown>> = {},
): CoverageNamespace =>
  ({
    id: "attributes",
    title: "Columns",
    docs: "clientapi/reference/attributes",
    probe: "attribute",
    members,
    ...overrides,
  }) as CoverageNamespace;

const documentOf = (
  namespaces: readonly CoverageNamespace[],
  gaps: CoverageDocument["gaps"] = [],
): CoverageDocument => ({
  source: "https://example.com/reference",
  onPremSource: "https://example.com/onprem",
  reviewed: "2026-01-01",
  liveVerified: "none",
  namespaces,
  gaps,
});

let root: string;
beforeEach(async () => {
  root = await mkdtemp(join(tmpdir(), "client-api-coverage-"));
});
afterEach(async () => {
  await rm(root, { recursive: true, force: true });
});

async function put(file: string, content: string): Promise<void> {
  await mkdir(dirname(join(root, file)), { recursive: true });
  await writeFile(join(root, file), content);
}

describe("the repository inventory", () => {
  it("is consistent, references existing tests and matches the generated markdown", async () => {
    expect(await checkClientApiCoverage(repoRoot)).toEqual([]);
  });

  it("lists only members that the fake really offers as implemented", async () => {
    const probes = await buildProbes();
    const doc = await loadCoverage(repoRoot);
    const missing = doc.namespaces.flatMap((ns) =>
      ns.members.flatMap((m) => probeFindings(ns, m, probes)),
    );
    expect(missing).toEqual([]);
  });
});

/** Problems of one member: unknown probe key, or an implemented member the probe lacks. */
function probeFindings(
  ns: CoverageNamespace,
  m: CoverageMember,
  probes: Readonly<Record<string, unknown>>,
): string[] {
  const key = probeOf(ns, m);
  if (key === undefined) {
    return [];
  }
  const probe = probes[key];
  if (!(key in probes)) {
    return [`${ns.id}/${m.name}: unknown probe ${key}`];
  }
  const offered = typeof probe === "object" && probe !== null && fakeMemberOf(m) in probe;
  return m.fake === "no" || offered ? [] : [`${ns.id}/${m.name}: ${key} has no ${fakeMemberOf(m)}`];
}

/** Calls a method of an untyped fake object. */
function call(target: unknown, method: string, ...args: unknown[]): unknown {
  return Reflect.apply(Reflect.get(target as object, method) as () => unknown, target, args);
}

const get = (target: unknown, property: string): unknown => Reflect.get(target as object, property);

/** Captures the argument a handler registered with `register` receives while `trigger` runs. */
async function capture(
  target: unknown,
  register: string,
  trigger: () => unknown,
  pick: (context: unknown) => unknown = (context) => call(context, "getEventArgs"),
): Promise<unknown> {
  let captured: unknown;
  call(target, register, (context: unknown) => {
    captured = pick(context);
  });
  await trigger();
  return captured;
}

/** Arguments of the form OnLoad event (the data OnLoad event has fewer members). */
async function loadArgs(form: unknown): Promise<unknown> {
  let captured: unknown;
  const handler = (context: unknown): void => {
    captured = call(context, "getEventArgs");
  };
  await call(form, "triggerLoad", { handlers: [handler] });
  return captured;
}

/**
 * The fake is loaded with the test file, not inside a test: StrykerJS then counts the module set-up of
 * the fake (constants, lookup tables) as static code instead of tying its mutants to this one test,
 * which only checks member names and cannot kill them.
 */
const fakeUrl = new URL("../../../src/testing/ts/xrm-fake/src/index.ts", import.meta.url).href;
const fake = (await import(fakeUrl)) as Record<string, (...args: unknown[]) => unknown>;

/** Fake objects the inventory refers to by probe key. */
async function buildProbes(): Promise<Record<string, unknown>> {
  const form = fake["createFormContext"]?.({
    entityName: "account",
    id: "11111111-1111-1111-1111-111111111111",
    primaryAttribute: "name",
    attributes: {
      name: { type: "string", value: "A" },
      code: { type: "optionset", value: 1, options: [{ value: 1, text: "One" }] },
      due: { type: "datetime", value: null, format: "datetime" },
      parent: { type: "lookup", value: null, targets: ["account"] },
    },
    controls: { contacts: { type: "subgrid", entityName: "contact" } },
    tabs: { general: { sections: { main: { controls: ["name", "contacts"] } } } },
    process: { id: "p", name: "Process", stages: [{ id: "s1", name: "One" }] },
  });
  const data = get(form, "data");
  const entity = get(data, "entity");
  const process = get(data, "process");
  const ui = get(form, "ui");
  const attribute = call(form, "attribute", "name");
  const lookup = call(form, "control", "parent");
  const gridControl = call(form, "gridControl", "contacts");
  const formSelector = get(ui, "formSelector");
  const globalContext = get(form, "globalContext");
  const xrm = fake["createXrm"]?.({ formContext: form });
  return {
    form,
    data,
    entity,
    process,
    ui,
    attribute,
    gridControl,
    formSelector,
    globalContext,
    xrm,
    eventContext: await capture(
      attribute,
      "addOnChange",
      () => call(attribute, "fireOnChange"),
      (context) => context,
    ),
    saveArgs: await capture(entity, "addOnSave", () => call(form, "triggerSave")),
    postSaveArgs: await capture(entity, "addOnPostSave", () => call(form, "triggerSave")),
    loadArgs: await loadArgs(form),
    tagClickArgs: await capture(lookup, "addOnLookupTagClick", () =>
      call(lookup, "triggerLookupTagClick", { id: "x", entityType: "account" }),
    ),
    stageArgs: await capture(process, "addOnStageChange", () =>
      call(process, "triggerStageChange"),
    ),
    statusArgs: await capture(process, "addOnProcessStatusChange", () =>
      call(process, "triggerProcessStatusChange"),
    ),
    collection: get(ui, "controls"),
    processObject: call(process, "getActiveProcess"),
    stage: call(process, "getActiveStage"),
    formItem: call(get(formSelector, "items"), "get", 0),
    headerSection: get(ui, "headerSection"),
    uiProcess: get(ui, "process"),
    tab: call(form, "tab", "general"),
    section: call(form, "section", "general", "main"),
    control: call(form, "control", "name"),
    lookupControl: lookup,
    optionSetControl: call(form, "control", "code"),
    dateControl: call(form, "control", "due"),
    grid: call(gridControl, "getGrid"),
    app: get(xrm, "App"),
    device: get(xrm, "Device"),
    encoding: get(xrm, "Encoding"),
    panel: get(xrm, "Panel"),
    navigation: get(xrm, "Navigation"),
    utility: get(xrm, "Utility"),
    webApi: get(xrm, "WebApi"),
    client: get(globalContext, "client"),
    organizationSettings: get(globalContext, "organizationSettings"),
    userSettings: get(globalContext, "userSettings"),
  };
}

describe("member defaults", () => {
  it("uses the name as symbol and the symbol as fake member unless overridden", () => {
    expect(symbolOf(member())).toBe("getValue");
    expect(symbolOf(member({ symbol: "addOnSave" }))).toBe("addOnSave");
    expect(fakeMemberOf(member({ symbol: "addOnSave" }))).toBe("addOnSave");
    expect(fakeMemberOf(member({ symbol: "a", fakeMember: "triggerSave" }))).toBe("triggerSave");
  });

  it("takes the member probe before the namespace probe", () => {
    expect(probeOf(namespace([]), member())).toBe("attribute");
    expect(probeOf(namespace([]), member({ probe: "control" }))).toBe("control");
    expect(probeOf(namespace([], { probe: undefined }), member())).toBeUndefined();
  });

  it("labels test files with their package and file name", () => {
    expect(testLabel("src/testing/ts/xrm-fake/test/control.test.ts")).toBe("xrm-fake/control");
    expect(testLabel("templates/p/frontend/test/sub/form.test.ts")).toBe("frontend/sub/form");
    expect(testLabel("test/a.test.ts")).toBe("/a");
    expect(testLabel("p/test/x.test.tsx")).toBe("p/x.test.tsx");
    expect(testLabel("p/test/aXtest.ts")).toBe("p/aXtest.ts");
    expect(testLabel("p/test/a.testXts")).toBe("p/a.testXts");
  });
});

describe("validateCoverage", () => {
  it("accepts a consistent inventory", () => {
    const doc = documentOf(
      [
        namespace([
          member(),
          member({ name: "addOnChange", runtime: "yes", runtimeRef: "src/a.ts" }),
          member({ name: "isValid", fake: "no", onPrem91: "unknown", runtime: "partial" }),
        ]),
        namespace([member({ fake: "no" })], { id: "other", probe: undefined }),
      ],
      [{ title: "Gap", member: "attributes/isValid", why: "why" }],
    );
    expect(validateCoverage(doc)).toEqual([]);
  });

  it("reports every rule a member breaks", () => {
    const bad = (overrides: Partial<Record<keyof CoverageMember, unknown>>): CoverageMember =>
      member(overrides as Partial<CoverageMember>);
    const doc = documentOf(
      [
        namespace([
          bad({ onPrem91: "maybe" }),
          bad({ name: "a", runtime: "some" }),
          bad({ name: "b", fake: "some" }),
          bad({ name: "c", runtime: "yes" }),
        ]),
        namespace([member({ name: "d", fake: "partial" })], { id: "x", probe: undefined }),
      ],
      [{ title: "Gap", member: "attributes/missing", why: "" }],
    );
    expect(validateCoverage(doc)).toEqual([
      "attributes/getValue: onPrem91 must be yes, no or unknown",
      "attributes/a: runtime and fake must be yes, partial or no",
      "attributes/b: runtime and fake must be yes, partial or no",
      "attributes/c: runtime yes needs a runtimeRef",
      "x/d: implemented by the fake but has no probe",
      'gap "Gap": unknown member attributes/missing',
    ]);
  });

  it("reports duplicate members once per repetition", () => {
    const doc = documentOf([namespace([member(), member({ kind: "x" }), member()])]);
    expect(validateCoverage(doc)).toEqual([
      "attributes/getValue: duplicate member",
      "attributes/getValue: duplicate member",
    ]);
  });
});

describe("checkReferences", () => {
  it("requires test and runtime files to exist and to mention the symbol", async () => {
    await put("t/ok.test.ts", "x.getValue();");
    await put("t/other.test.ts", "x.setValue();");
    await put("src/r.ts", "addOnSave(handler)");
    const doc = documentOf([
      namespace([
        member({ tests: ["t/ok.test.ts", "t/other.test.ts", "t/gone.test.ts"] }),
        member({ name: "OnSave", symbol: "addOnSave", runtimeRef: "src/r.ts" }),
        member({ name: "x", runtimeRef: "src/r.ts" }),
      ]),
    ]);
    expect(await checkReferences(root, doc)).toEqual([
      "attributes/getValue: t/other.test.ts does not mention getValue",
      "attributes/getValue: t/gone.test.ts does not exist",
      "attributes/x: src/r.ts does not mention x",
    ]);
  });
});

describe("renderCoverage", () => {
  it("escapes table cells, marks deprecated members and links absolute docs as given", () => {
    const doc = documentOf([
      namespace(
        [
          member({ deprecated: true, notes: "a | b", tests: ["p/test/one.test.ts"] }),
          member({ name: "x", deprecated: false, tests: ["p/test/a.test.ts", "q/test/b.test.ts"] }),
        ],
        { docs: "https://example.com/page" },
      ),
    ]);
    const text = renderCoverage(doc);
    expect(text).toContain(
      "| `getValue` (deprecated) | method | yes | no | yes | p/one | a \\| b |\n" +
        "| `x` | method | yes | no | yes | p/a, q/b |  |\n",
    );
    expect(text).toContain("Reference: <https://example.com/page>");
    expect(text.endsWith("|  |\n")).toBe(true);
  });

  it("counts members and rounds percentages", () => {
    const doc = documentOf([
      namespace([
        member({ runtime: "yes", tests: ["a"] }),
        member({ name: "b", runtime: "partial", fake: "partial", onPrem91: "no", tests: ["a"] }),
        member({ name: "c", fake: "no", onPrem91: "unknown" }),
      ]),
    ]);
    const text = renderCoverage(doc);
    expect(text).toContain("| Columns | 3 | 1 (33%) | 1 / 2 (67%) | 1 / 2 (67%) | 2 (67%) |\n");
    expect(text).toContain("| **Total** | 3 | 1 (33%) | 1 / 2 (67%) | 1 / 2 (67%) | 2 (67%) |\n");
    expect(text).toContain(
      "Reference: <https://learn.microsoft.com/power-apps/developer/model-driven-apps/clientapi/reference/attributes>",
    );
  });

  it("numbers the gaps", () => {
    const doc = documentOf(
      [namespace([member()])],
      [
        { title: "One", member: "attributes/getValue", why: "first" },
        { title: "Two", member: "attributes/getValue", why: "second" },
      ],
    );
    expect(renderCoverage(doc)).toContain(
      "## Top 2 gaps\n\n1. **One** (`attributes/getValue`): first\n2. **Two** (`attributes/getValue`): second\n\n## Members\n",
    );
  });
});

describe("checkClientApiCoverage", () => {
  const doc = documentOf([namespace([member({ tests: ["t/a.test.ts"] })])]);

  async function seed(markdown?: string): Promise<void> {
    await put(COVERAGE_JSON, JSON.stringify(doc));
    await put("t/a.test.ts", "getValue");
    if (markdown !== undefined) {
      await put(COVERAGE_MARKDOWN, markdown);
    }
  }

  it("reports missing and stale markdown", async () => {
    const drift = [`${COVERAGE_MARKDOWN} is out of date; run npm run docs:client-api`];
    await seed();
    expect(await checkClientApiCoverage(root)).toEqual(drift);
    await seed(`${renderCoverage(doc)}x`);
    expect(await checkClientApiCoverage(root)).toEqual(drift);
  });

  it("writes the markdown, after which the check passes", async () => {
    await seed();
    await writeClientApiCoverage(root);
    expect(await readFile(join(root, COVERAGE_MARKDOWN), "utf8")).toBe(renderCoverage(doc));
    expect(await checkClientApiCoverage(root)).toEqual([]);
  });

  it("combines structural, reference and drift findings", async () => {
    await put(
      COVERAGE_JSON,
      JSON.stringify(documentOf([namespace([member({ runtime: "yes", tests: ["t/no.ts"] })])])),
    );
    expect(await checkClientApiCoverage(root)).toEqual([
      "attributes/getValue: runtime yes needs a runtimeRef",
      "attributes/getValue: t/no.ts does not exist",
      `${COVERAGE_MARKDOWN} is out of date; run npm run docs:client-api`,
    ]);
  });
});

describe("clientApiCoverageStep", () => {
  it("passes on a clean inventory and lists the findings otherwise", async () => {
    const step = clientApiCoverageStep(root);
    expect(step.name).toBe("client api coverage");
    await put(COVERAGE_JSON, JSON.stringify(documentOf([namespace([member()])])));
    await writeClientApiCoverage(root);
    await expect(step.run()).resolves.toBe("");
    await put(COVERAGE_MARKDOWN, "stale");
    await expect(step.run()).rejects.toThrow(
      new Error(
        `client api coverage: 1 finding(s)\n${COVERAGE_MARKDOWN} is out of date; run npm run docs:client-api`,
      ),
    );
    await put(COVERAGE_JSON, JSON.stringify(documentOf([namespace([member({ tests: ["t"] })])])));
    await expect(step.run()).rejects.toThrow(
      new Error(
        `client api coverage: 2 finding(s)\nattributes/getValue: t does not exist\n${COVERAGE_MARKDOWN} is out of date; run npm run docs:client-api`,
      ),
    );
  });

  it("is part of the fast and the full pipeline", async () => {
    for (const kind of ["fast", "full"] as const) {
      const names = (await buildPipeline(kind, root)).map((step) => step.name);
      expect(names).toContain("client api coverage");
    }
  });
});

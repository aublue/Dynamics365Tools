// SPDX-License-Identifier: MIT
import { mkdtempSync, readFileSync, rmSync, statSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { runInNewContext } from "node:vm";
import { DEFAULT_BUDGET_BYTES, type RegistrationSummary } from "@d365tools/webresource-build";
import {
  createFormContext,
  type FakeAttribute,
  type FakeControl,
  type FakeFormContext,
} from "@d365tools/xrm-fake";
import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it, vi } from "vitest";
import webpack, { type Configuration } from "webpack";
import { onLoad as sourceOnLoad } from "../forms/account/AccountMainForm.entry.ts";
import createConfig from "../webpack.config.ts";

type OnLoad = (context: Xrm.Events.LoadEventContext) => unknown;

function accountForm(name: string, creditLimit: number): FakeFormContext {
  return createFormContext({
    entityName: "account",
    attributes: {
      name: { type: "string", value: name },
      creditlimit: { type: "money", value: creditLimit },
      accountnumber: { type: "string", value: null },
      revenue: { type: "money", value: null },
      numberofemployees: { type: "integer", value: null },
    },
  });
}

/** Texts of the notifications shown on the control of a column. */
function notifications(form: FakeFormContext, name: string): string[] {
  const control = form.getControl<FakeControl>(name);
  return (control?.getNotifications() ?? []).flatMap((notification) => notification.messages);
}

function attribute(form: FakeFormContext, name: string): FakeAttribute {
  return form.data.entity.attributes.get(name) as unknown as FakeAttribute;
}

async function load(onLoad: OnLoad, form: FakeFormContext): Promise<void> {
  await form.triggerLoad({ handlers: [onLoad] });
}

/** What the form does, independent of whether the entry comes from source or from the built file. */
function describeBehavior(entry: () => OnLoad): void {
  // The loader logs failing handlers as errors, so no error means every handler ran cleanly.
  const errors = vi.spyOn(console, "error").mockImplementation(() => undefined);
  beforeEach(() => {
    errors.mockClear();
  });
  afterEach(() => {
    expect(errors).not.toHaveBeenCalled();
  });

  it("trims the name on load", async () => {
    const form = accountForm("  Contoso  ", 0);

    await load(entry(), form);

    expect(attribute(form, "name").getValue()).toBe("Contoso");
  });

  it("leaves an empty name and a form without name column alone", async () => {
    const empty = accountForm("x", 0);
    attribute(empty, "name").setValue(null);
    const without = createFormContext({
      entityName: "account",
      attributes: { creditlimit: { type: "money", value: 0 } },
    });

    await load(entry(), empty);
    await load(entry(), without);

    expect(attribute(empty, "name").getValue()).toBeNull();
  });

  it("trims the name when the user changes it", async () => {
    const form = accountForm("Contoso", 0);
    await load(entry(), form);

    attribute(form, "name").simulateUserInput("Fabrikam ");

    expect(attribute(form, "name").getValue()).toBe("Fabrikam");
  });

  it.each([
    [5_000_000, 1_000_000],
    [-5, 0],
    [250_000, 250_000],
  ])("limits a credit limit of %d to %d", async (requested, expected) => {
    const form = accountForm("Contoso", 0);
    await load(entry(), form);

    attribute(form, "creditlimit").simulateUserInput(requested);

    expect(attribute(form, "creditlimit").getValue()).toBe(expected);
  });

  it("shows a rule failure on the changed column and clears it once fixed", async () => {
    const form = accountForm("Contoso", 0);
    await load(entry(), form);

    attribute(form, "accountnumber").simulateUserInput("12");
    const shown = notifications(form, "accountnumber");
    attribute(form, "accountnumber").simulateUserInput("DE-1234");

    expect(shown).toEqual(["The value does not have the expected format. (validation.pattern)"]);
    expect(notifications(form, "accountnumber")).toEqual([]);
  });

  it("blocks the save while a rule fails and shows every failing column", async () => {
    const form = accountForm("Contoso", 0);
    await load(entry(), form);
    attribute(form, "name").setValue(null);
    attribute(form, "revenue").setValue(2_000_000);

    const result = await form.triggerSave();

    expect(result.saved).toBe(false);
    expect(notifications(form, "name")).toEqual(["Enter a value. (validation.required)"]);
    expect(notifications(form, "numberofemployees")).toEqual([
      "Enter a value. (validation.required)",
    ]);
    expect(form.ui.getFormNotifications().map((notification) => notification.message)).toEqual([
      "Enter a value. (validation.required)",
    ]);
  });

  it("saves a valid account", async () => {
    const form = accountForm("Contoso", 0);
    await load(entry(), form);
    attribute(form, "revenue").setValue(2_000_000);
    attribute(form, "numberofemployees").setValue(12);

    const result = await form.triggerSave();

    expect(result.saved).toBe(true);
    expect(notifications(form, "numberofemployees")).toEqual([]);
  });

  it("leaves a cleared credit limit alone", async () => {
    const form = accountForm("Contoso", 10);
    await load(entry(), form);

    attribute(form, "creditlimit").simulateUserInput(null);

    expect(attribute(form, "creditlimit").getValue()).toBeNull();
  });
}

describe("account main form from source", () => {
  describeBehavior(() => sourceOnLoad);
});

describe("account main form as built web resource", () => {
  const output = mkdtempSync(join(tmpdir(), "template-frontend-"));
  const file = join(output, "acme_/forms/account/AccountMainForm.js");
  let builtOnLoad: OnLoad | undefined;

  beforeAll(async () => {
    const [config] = createConfig(undefined, { mode: "production" });
    const target: Configuration = { ...config, output: { ...config?.output, path: output } };
    const errors = await new Promise<string[]>((resolve, reject) => {
      webpack(target, (error, stats) => {
        if (error instanceof Error || stats === undefined) {
          reject(error ?? new Error("no stats"));
        } else {
          resolve(stats.compilation.errors.map((problem) => problem.message));
        }
      });
    });
    expect(errors).toEqual([]);
    // The globals a browser provides and the runtime reads.
    const sandbox: Record<string, unknown> = { URLSearchParams, console, crypto, performance };
    runInNewContext(readFileSync(file, "utf8"), sandbox);
    const namespace = sandbox["acme"] as {
      forms: { account: { AccountMainForm: { onLoad: OnLoad } } };
    };
    builtOnLoad = namespace.forms.account.AccountMainForm.onLoad;
  });

  afterAll(() => {
    rmSync(output, { recursive: true, force: true });
  });

  describeBehavior(() => {
    if (builtOnLoad === undefined) {
      throw new Error("the web resource was not built");
    }
    return builtOnLoad;
  });

  it("stays within the size budget", () => {
    expect(statSync(file).size).toBeLessThan(DEFAULT_BUDGET_BYTES);
  });

  it("is listed in the registration summary", () => {
    const summary = JSON.parse(
      readFileSync(join(output, "registration-summary.json"), "utf8"),
    ) as RegistrationSummary;

    expect(summary.forms).toEqual([
      {
        webResourceName: "acme_/forms/account/AccountMainForm.js",
        functionName: "acme.forms.account.AccountMainForm.onLoad",
        scripts: ["forms/account/AccountName.script.ts", "forms/account/CreditLimit.script.ts"],
        sizeBytes: statSync(file).size,
      },
    ]);
  });
});

describe("webpack configuration", () => {
  it("builds for production unless development is requested", () => {
    expect(createConfig(undefined, {}).map((config) => config.mode)).toEqual([
      "production",
      "production",
    ]);
    expect(createConfig(undefined, { mode: "development" }).map((config) => config.mode)).toEqual([
      "development",
      "development",
    ]);
  });

  it("writes the web resources and the rules bundle to their own folders", () => {
    const paths = createConfig(undefined, {}).map((config) => config.output?.path);

    expect(paths[0]).toMatch(/dist[\\/]Main[\\/]WebResources$/);
    expect(paths[1]).toMatch(/dist[\\/]validation$/);
  });
});

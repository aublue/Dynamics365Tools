// SPDX-License-Identifier: MIT
import type { Class } from "@d365tools/di";
import { defineEntry, translationKey } from "@d365tools/i18n";
import { BufferingLogger, type ILogger } from "@d365tools/logging";
import { createFormContext, type FakeFormContext, type FormSpec } from "@d365tools/xrm-fake";
import {
  Tokens,
  bindValue,
  createFormEntry,
  type FormEntry,
  type FormEntryConfig,
  type FormScriptClass,
  type IFormScript,
  type FormTypeBase,
} from "../src/index.ts";

/** Hand-written stand-in for the form type the generator will emit for the account main form. */
export interface AccountMainFormContext extends FormTypeBase {
  readonly attributes: "name" | "creditlimit" | "parentaccountid";
  readonly controls: "name" | "creditlimit" | "parentaccountid" | "header_name" | "contacts";
  readonly lookups: "parentaccountid";
  readonly tabs: "general" | "details";
  readonly subgrids: "contacts";
}

/** Hand-written stand-in for the generated names of the account table and its main form. */
export const Account = {
  Fields: { Name: "name", CreditLimit: "creditlimit", ParentAccountId: "parentaccountid" },
  Controls: { HeaderName: "header_name", Contacts: "contacts" },
  Tabs: { General: "general", Details: "details" },
} as const;

/** Correlation id of every form load started through the harness. */
export const CORRELATION_ID = "correlation-1";

export const ACCOUNT_ID = "7d2b9f4e-1c3a-4e5f-9a8b-0c1d2e3f4a5b";

export function accountForm(overrides: Partial<FormSpec> = {}): FakeFormContext {
  return createFormContext({
    entityName: "account",
    id: ACCOUNT_ID,
    primaryAttribute: "name",
    attributes: {
      name: { type: "string", value: "Contoso" },
      creditlimit: { type: "money", value: 0 },
      parentaccountid: { type: "lookup", value: null, targets: ["account"] },
    },
    controls: {
      header_name: { attribute: "name" },
      contacts: { type: "subgrid", entityName: "contact" },
    },
    tabs: {
      general: { sections: { main: { controls: ["name", "creditlimit", "parentaccountid"] } } },
      details: { sections: { related: { controls: ["contacts"] } } },
    },
    ...overrides,
  });
}

/** Records what the test scripts did, in order. */
export class Trace {
  readonly events: string[] = [];

  add(event: string): void {
    this.events.push(event);
  }
}

/** Base of the test scripts: logger and trace from the container. */
export abstract class TracingScript {
  static readonly inject: readonly unknown[] = [Tokens.Logger, Trace];

  constructor(
    readonly logger: ILogger,
    protected readonly trace: Trace,
  ) {}
}

export const account_creditLimitTooHigh = defineEntry(
  translationKey("account.creditLimitTooHigh"),
  {
    en: "The credit limit must not exceed {max}.",
    de: "Das Kreditlimit darf {max} nicht überschreiten.",
  },
);

/** Keeps debug entries apart, so tests can assert on the entries that matter in production. */
export class TestLogger extends BufferingLogger {
  readonly debugEntries: { message: string; context: unknown }[] = [];

  public override debug(message: string, context?: Readonly<Record<string, unknown>>): void {
    this.debugEntries.push({ message, context });
  }
}

/** A script class as tests write it, without the `scriptName` the entry types require. */
export type TestScriptClass = Class<IFormScript<AccountMainFormContext>>;

/**
 * Gives test scripts their class name as `scriptName` (unless they declare their own), as every
 * production script must. Returns the same classes.
 */
export function named(
  scripts: readonly TestScriptClass[],
): FormScriptClass<AccountMainFormContext>[] {
  return scripts.map((script) => {
    if (!Object.hasOwn(script, "scriptName")) {
      Object.defineProperty(script, "scriptName", { value: script.name });
    }
    return script as FormScriptClass<AccountMainFormContext>;
  });
}

export interface Harness {
  readonly form: FakeFormContext;
  readonly logger: TestLogger;
  readonly trace: Trace;
  readonly onLoad: FormEntry;
  /** Fires the form OnLoad event with the entry as the form editor registration. */
  readonly load: (dataLoadState?: XrmEnum.FormDataLoadState) => Promise<unknown>;
}

/** Builds a form with an entry for the given scripts, a buffering logger and a shared trace. */
export function harness(
  scripts: readonly TestScriptClass[],
  options: Partial<FormEntryConfig<AccountMainFormContext>> = {},
  spec: Partial<FormSpec> = {},
): Harness {
  const form = accountForm(spec);
  const logger = new TestLogger();
  const trace = new Trace();
  const onLoad = createFormEntry<AccountMainFormContext>({
    scripts: named(scripts),
    logger,
    createCorrelationId: () => CORRELATION_ID,
    translations: [account_creditLimitTooHigh],
    ...options,
    services: [bindValue(Trace, trace), ...(options.services ?? [])],
  });
  return {
    form,
    logger,
    trace,
    onLoad,
    load: (dataLoadState) =>
      form.triggerLoad({
        handlers: [onLoad],
        ...(dataLoadState === undefined ? {} : { dataLoadState }),
      }),
  };
}

/** Lets promise chains started by events the platform does not await run to completion. */
export function settle(): Promise<void> {
  return new Promise((resolve) => {
    setTimeout(resolve, 0);
  });
}

/** A promise that resolves after a macrotask, to prove that the loader awaits handlers. */
export function later<T>(value: T): Promise<T> {
  return new Promise((resolve) => {
    setTimeout(() => {
      resolve(value);
    }, 1);
  });
}

/** Log entries as `level message` with the given context property appended. */
export function logLines(logger: BufferingLogger, property = "script"): string[] {
  return logger.entries.map(
    (entry) => `${entry.level} ${entry.message} ${String(entry.context?.[property])}`,
  );
}

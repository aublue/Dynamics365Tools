// SPDX-License-Identifier: MIT
import type { ILogger } from "@d365tools/logging";
import { FormDataLoadState } from "@d365tools/xrm-fake";
import { describe, expect, it, vi } from "vitest";
import {
  DEFAULT_SAVE_WARNING_MS,
  LogKeys,
  Tokens,
  bindValue,
  createFormEntry,
  on,
  runOnLoad,
  type FieldEventContext,
  type FieldHandlers,
  type IFieldWriter,
  type IOnChange,
  type IOnDataLoad,
  type IOnLoad,
  type IOnSave,
} from "../src/index.ts";
import { DataLoadGate } from "../src/session.ts";
import {
  Account,
  CORRELATION_ID,
  TestLogger,
  Trace,
  TracingScript,
  accountForm,
  harness,
  later,
  logLines,
  named,
  type AccountMainFormContext,
} from "./fixtures.ts";

type Form = AccountMainFormContext;

describe("scriptName", () => {
  it("is used in log entries instead of the class name", async () => {
    class Renamed extends TracingScript implements IOnLoad<Form> {
      static readonly scriptName = "AddressScript";
      onLoad(): void {
        throw new Error("boom");
      }
    }
    const { load, logger } = harness([Renamed]);

    await load();

    expect(logLines(logger)).toEqual([`error ${LogKeys.handlerFailed} AddressScript`]);
    expect(logger.debugEntries[0]?.context).toMatchObject({ scripts: ["AddressScript"] });
  });

  it("falls back to the class name for a script without one", async () => {
    class Unnamed extends TracingScript implements IOnLoad<Form> {
      onLoad(): void {
        throw new Error("boom");
      }
    }
    const logger = new TestLogger();
    const form = accountForm();
    const onLoad = createFormEntry<Form>({
      scripts: [Unnamed as never],
      logger,
      services: [],
    });

    await form.triggerLoad({ handlers: [onLoad] });

    expect(logLines(logger).at(-1)).toBe(`error ${LogKeys.loadFailed} undefined`);
  });

  it("is required by the type of the entry", () => {
    class Unnamed extends TracingScript {}

    // @ts-expect-error a script class without `scriptName` is not accepted
    const entry = createFormEntry<Form>({ scripts: [Unnamed] });

    expect(entry).toBeTypeOf("function");
  });
});

describe("runOnLoad", () => {
  class Visibility extends TracingScript implements IOnLoad<Form>, IOnChange<Form> {
    readonly onChange: FieldHandlers<Form> = [
      runOnLoad(on([Account.Fields.Name, Account.Fields.CreditLimit], this.update, "x")),
      on([Account.Fields.ParentAccountId], this.never),
    ];

    onLoad(): void {
      this.trace.add("Visibility.onLoad");
    }

    update(context: FieldEventContext<Form>, tag: string): void {
      this.trace.add(`update ${context.name} ${tag} ${JSON.stringify(context.element.getValue())}`);
    }

    never(): void {
      this.trace.add("never");
    }
  }

  it("runs the flagged handler once per column during load, after the onLoad of its script", async () => {
    const { form, load, trace } = harness([Visibility]);

    await load();
    expect(trace.events).toEqual([
      "Visibility.onLoad",
      'update name x "Contoso"',
      "update creditlimit x 0",
    ]);

    trace.events.length = 0;
    form.attribute("name").fireOnChange();
    expect(trace.events).toEqual(['update name x "Contoso"']);
  });

  it("runs after the onLoad of the script and before the next script", async () => {
    class Next extends TracingScript implements IOnLoad<Form> {
      onLoad(): void {
        this.trace.add("Next.onLoad");
      }
    }
    const { load, trace } = harness([Visibility, Next]);

    await load();

    expect(trace.events).toEqual([
      "Visibility.onLoad",
      'update name x "Contoso"',
      "update creditlimit x 0",
      "Next.onLoad",
    ]);
  });

  it("awaits asynchronous handlers and isolates failures", async () => {
    class Mixed extends TracingScript implements IOnChange<Form> {
      readonly onChange: FieldHandlers<Form> = [
        runOnLoad(on([Account.Fields.Name], this.slow)),
        runOnLoad(on([Account.Fields.CreditLimit], this.broken)),
        runOnLoad(on([Account.Fields.ParentAccountId], this.after)),
      ];

      async slow(): Promise<void> {
        await later(undefined);
        this.trace.add("slow");
      }

      broken(): void {
        throw new Error("boom");
      }

      after(): void {
        this.trace.add("after");
      }
    }
    const { load, logger, trace } = harness([Mixed]);

    await load();

    expect(trace.events).toEqual(["slow", "after"]);
    expect(logLines(logger, "event")).toEqual([`error ${LogKeys.handlerFailed} onChange`]);
  });

  it("skips columns that are not on the form without a second warning", async () => {
    const { load, logger, trace } = harness(
      [Visibility],
      {},
      { attributes: { name: { type: "string", value: "A" } }, controls: {}, tabs: {} },
    );

    await load();

    expect(trace.events).toEqual(["Visibility.onLoad", 'update name x "A"']);
    expect(logger.entries.map((entry) => [entry.level, entry.message])).toEqual([
      ["warn", LogKeys.elementMissing],
      ["warn", LogKeys.elementMissing],
    ]);
  });

  it("does not run for a script whose onLoad failed", async () => {
    class Failing extends Visibility {
      override onLoad(): void {
        throw new Error("boom");
      }
    }
    const { load, trace } = harness([Failing]);

    await load();

    expect(trace.events).toEqual([]);
  });
});

describe("onSave duration", () => {
  function timedSave(duration: number, options: { saveWarningMs?: number } = {}) {
    let now = 1000;
    class Slow extends TracingScript implements IOnSave<Form> {
      onSave(): void {
        now += duration;
      }
    }
    class Fast extends TracingScript implements IOnSave<Form> {
      onSave(): void {
        now += 5;
      }
    }
    return harness([Slow, Fast], { clock: () => now, ...options });
  }

  it("warns with the time per script when the handlers take longer than the threshold", async () => {
    const { form, load, logger } = timedSave(2500);
    await load();

    await form.triggerSave();

    expect(logger.entries).toEqual([
      {
        level: "warn",
        message: LogKeys.saveSlow,
        context: {
          correlationId: CORRELATION_ID,
          totalMs: 2505,
          thresholdMs: DEFAULT_SAVE_WARNING_MS,
          handlers: [
            { script: "Slow", ms: 2500 },
            { script: "Fast", ms: 5 },
          ],
        },
      },
    ]);
  });

  it("does not warn at the threshold, and honors a configured one", async () => {
    const exact = timedSave(1995);
    await exact.load();
    await exact.form.triggerSave();
    expect(exact.logger.entries).toEqual([]);

    const strict = timedSave(100, { saveWarningMs: 99 });
    await strict.load();
    await strict.form.triggerSave();
    expect(strict.logger.entries.map((entry) => entry.message)).toEqual([LogKeys.saveSlow]);
    expect(strict.logger.entries[0]?.context).toMatchObject({ totalMs: 105, thresholdMs: 99 });
  });

  it("measures asynchronous handlers until they finish", async () => {
    let now = 0;
    class Async extends TracingScript implements IOnSave<Form> {
      async onSave(): Promise<void> {
        await later(undefined);
        now += 3000;
      }
    }
    const { form, load, logger } = harness([Async], { clock: () => now });
    await load();

    await form.triggerSave();

    expect(logger.entries[0]?.context).toMatchObject({
      totalMs: 3000,
      handlers: [{ script: "Async", ms: 3000 }],
    });
  });

  it("measures handlers that cancel the save, and skips the ones after", async () => {
    let now = 0;
    class Cancel extends TracingScript implements IOnSave<Form> {
      onSave(context: { preventDefault(): void }): void {
        now += 4000;
        context.preventDefault();
      }
    }
    class Skipped extends TracingScript implements IOnSave<Form> {
      onSave(): void {
        now += 1;
      }
    }
    const { form, load, logger } = harness([Cancel, Skipped], { clock: () => now });
    await load();

    await form.triggerSave();

    expect(logger.entries.at(-1)?.context).toMatchObject({
      totalMs: 4000,
      handlers: [{ script: "Cancel", ms: 4000 }],
    });
  });

  it("uses the real clock by default and stays quiet for a fast save", async () => {
    class Saves extends TracingScript implements IOnSave<Form> {
      onSave(): void {
        this.trace.add("saved");
      }
    }
    const { form, load, logger, trace } = harness([Saves]);
    await load();

    await form.triggerSave();

    expect(trace.events).toEqual(["saved"]);
    expect(logger.entries).toEqual([]);

    const now = vi.spyOn(performance, "now");
    now.mockReturnValueOnce(100).mockReturnValueOnce(100).mockReturnValue(9100);
    await form.triggerSave();
    now.mockRestore();

    expect(logger.entries.map((entry) => entry.message)).toEqual([LogKeys.saveSlow]);
    expect(logger.entries[0]?.context).toMatchObject({ totalMs: 9000 });
  });
});

describe("correlation id", () => {
  it("is added to every log entry of the form load", async () => {
    class Logs extends TracingScript implements IOnLoad<Form> {
      onLoad(): void {
        this.logger.info("script.info", { detail: 1 });
        this.logger.warn("script.warn");
        this.logger.error("script.error", { correlationId: "own" });
      }
    }
    const { load, logger } = harness([Logs]);

    await load();

    expect(logger.entries.map((entry) => [entry.level, entry.context?.["correlationId"]])).toEqual([
      ["info", CORRELATION_ID],
      ["warn", CORRELATION_ID],
      ["error", "own"],
    ]);
    expect(
      logger.debugEntries.map(
        (entry) => (entry.context as Record<string, unknown>)["correlationId"],
      ),
    ).toEqual([CORRELATION_ID]);
  });

  it("is a different random id for every form load by default", async () => {
    class Logs extends TracingScript implements IOnLoad<Form> {
      onLoad(): void {
        this.logger.info("script.info");
      }
    }
    const ids: unknown[] = [];
    for (let index = 0; index < 2; index += 1) {
      const logger = new TestLogger();
      const onLoad = createFormEntry<Form>({
        scripts: named([Logs]),
        logger,
        services: [bindValue(Trace, new Trace())],
      });
      await accountForm().triggerLoad({ handlers: [onLoad] });
      ids.push(logger.entries[0]?.context?.["correlationId"]);
    }

    expect(ids[0]).toMatch(/^[0-9a-f-]{36}$/);
    expect(ids[1]).toMatch(/^[0-9a-f-]{36}$/);
    expect(ids[0]).not.toBe(ids[1]);
  });
});

describe("FieldWriter", () => {
  class Writer extends TracingScript implements IOnLoad<Form>, IOnChange<Form> {
    static override readonly inject = [Tokens.Logger, Trace, Tokens.FieldWriter] as const;
    readonly onChange: FieldHandlers<Form> = [on([Account.Fields.Name], this.nameChanged)];

    constructor(
      logger: ILogger,
      trace: Trace,
      private readonly writer: IFieldWriter<Form>,
    ) {
      super(logger, trace);
    }

    onLoad(): void {
      this.trace.add(`set ${String(this.writer.setAndNotify("name", "Fabrikam"))}`);
      this.trace.add(`missing ${String(this.writer.setAndNotify("nope" as never, 1))}`);
    }

    nameChanged(context: FieldEventContext<Form>): void {
      this.trace.add(`changed ${JSON.stringify(context.element.getValue())}`);
    }
  }

  it("sets the value and raises OnChange", async () => {
    const { form, load, logger, trace } = harness([Writer]);

    await load();

    expect(form.attribute("name").getValue()).toBe("Fabrikam");
    expect(trace.events).toEqual(['changed "Fabrikam"', "set true", "missing false"]);
    expect(logger.entries).toEqual([
      {
        level: "warn",
        message: LogKeys.elementMissing,
        context: { correlationId: CORRELATION_ID, event: "setAndNotify", name: "nope" },
      },
    ]);
  });
});

describe("start failure reporting", () => {
  class Broken extends TracingScript {
    constructor() {
      super(undefined as never, undefined as never);
      throw new Error("boom");
    }
  }
  const throwingTranslations = {
    [Symbol.iterator](): Iterator<never> {
      throw new Error("translations broken");
    },
  };

  it("falls back to a key-only notification when the translator fails", async () => {
    const { form, load, logger } = harness([Broken], { translations: throwingTranslations });

    await expect(load()).resolves.toBeDefined();

    expect(form.ui.getFormNotifications().map((notification) => notification.message)).toEqual([
      "formRuntime.loadFailed",
    ]);
    expect(logLines(logger, "event")).toEqual([
      `error ${LogKeys.loadFailed} undefined`,
      `warn ${LogKeys.notificationFailed} undefined`,
    ]);
    expect(logger.entries[1]?.context?.["error"]).toEqual(new Error("translations broken"));
  });

  it("never lets a failing notification escape to the platform", async () => {
    const { form, load, logger } = harness([Broken]);
    vi.spyOn(form.ui, "setFormNotification").mockImplementation(() => {
      throw new Error("ui broken");
    });

    await expect(load()).resolves.toBeDefined();

    expect(logger.entries.map((entry) => entry.message)).toEqual([
      LogKeys.loadFailed,
      LogKeys.notificationFailed,
    ]);
    expect(logger.entries[1]?.context?.["error"]).toEqual(new Error("ui broken"));
  });
});

describe("data load of the first OnLoad", () => {
  class Counting extends TracingScript implements IOnDataLoad<Form> {
    onDataLoad(context: { dataLoadState: number }): void {
      this.trace.add(`dataLoad ${String(context.dataLoadState)}`);
    }
  }

  it.each([FormDataLoadState.Save, FormDataLoadState.Refresh])(
    "runs onDataLoad once when the first OnLoad has state %s, and every later load again",
    async (state) => {
      const { form, load, trace } = harness([Counting]);

      await load(state);
      expect(trace.events).toEqual([`dataLoad ${String(state)}`]);

      await form.triggerSave();
      await form.data.refresh(false);
      expect(trace.events).toEqual([`dataLoad ${String(state)}`, "dataLoad 2", "dataLoad 3"]);
    },
  );

  it("runs onDataLoad once for the initial load", async () => {
    const { load, trace } = harness([Counting]);

    await load();

    expect(trace.events).toEqual(["dataLoad 1"]);
  });
});

describe("DataLoadGate", () => {
  it("consumes the handled state once and never admits the initial load", () => {
    const gate = new DataLoadGate();
    expect(gate.admit(FormDataLoadState.Save)).toBe(true);

    gate.markHandled(FormDataLoadState.Save);
    expect(gate.admit(FormDataLoadState.Save)).toBe(false);
    expect(gate.admit(FormDataLoadState.Save)).toBe(true);

    gate.markHandled(FormDataLoadState.Save);
    expect(gate.admit(FormDataLoadState.Refresh)).toBe(true);
    expect(gate.admit(FormDataLoadState.Save)).toBe(true);

    gate.markHandled(FormDataLoadState.InitialLoad);
    expect(gate.admit(FormDataLoadState.InitialLoad)).toBe(false);
    expect(gate.admit(FormDataLoadState.InitialLoad)).toBe(false);
  });
});

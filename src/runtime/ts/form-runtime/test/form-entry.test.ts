// SPDX-License-Identifier: MIT
import { DiError } from "@d365tools/di";
import type { ITranslator } from "@d365tools/i18n";
import type { ILogger } from "@d365tools/logging";
import { FormDataLoadState, installXrm } from "@d365tools/xrm-fake";
import { describe, expect, it } from "vitest";
import {
  LOAD_NOTIFICATION_ID,
  LogKeys,
  Tokens,
  bindValue,
  createFormEntry,
  formRuntime_loadFailed,
  type DataLoadEventContext,
  type IFormScript,
  type IOnDataLoad,
  type IOnLoad,
  type LoadEventContext,
} from "../src/index.ts";
import {
  TestLogger,
  Trace,
  TracingScript,
  accountForm,
  account_creditLimitTooHigh,
  CORRELATION_ID,
  harness,
  named,
  later,
  logLines,
  type AccountMainFormContext,
} from "./fixtures.ts";

type Form = AccountMainFormContext;

class FirstScript extends TracingScript implements IOnLoad<Form>, IOnDataLoad<Form> {
  onLoad(): void {
    this.trace.add("First.onLoad");
  }

  onDataLoad(context: DataLoadEventContext<Form>): void {
    this.trace.add(`First.onDataLoad ${String(context.dataLoadState)}`);
  }
}

class SecondScript extends TracingScript implements IOnLoad<Form>, IOnDataLoad<Form> {
  onLoad(): void {
    this.trace.add("Second.onLoad");
  }

  onDataLoad(context: DataLoadEventContext<Form>): void {
    this.trace.add(`Second.onDataLoad ${String(context.dataLoadState)}`);
  }
}

describe("createFormEntry: loading", () => {
  it("runs onLoad of every script, then onDataLoad with the initial state", async () => {
    const { load, trace } = harness([FirstScript, SecondScript]);

    await load();

    expect(trace.events).toEqual([
      "First.onLoad",
      "Second.onLoad",
      "First.onDataLoad 1",
      "Second.onDataLoad 1",
    ]);
  });

  it("stays synchronous when no handler is asynchronous", () => {
    const { form, onLoad, trace } = harness([FirstScript]);
    let result: unknown = "not called";

    // Calling the entry directly as the platform would, with the fake's event context.
    form.ui.addOnLoad((context) => {
      result = onLoad(context);
    });
    void form.triggerLoad();

    expect(result).toBeUndefined();
    expect(trace.events).toEqual(["First.onLoad", "First.onDataLoad 1"]);
  });

  it("hands the typed form context and the execution context to handlers", async () => {
    const seen: LoadEventContext<Form>[] = [];
    class ContextScript extends TracingScript implements IOnLoad<Form> {
      onLoad(context: LoadEventContext<Form>): void {
        seen.push(context);
      }
    }
    const { form, load } = harness([ContextScript]);

    await load();

    expect(seen).toHaveLength(1);
    expect(seen[0]?.formContext).toBe(form);
    expect(seen[0]?.executionContext.getFormContext()).toBe(form);
    expect(seen[0]?.executionContext.getEventArgs().getDataLoadState()).toBe(1);
  });

  it("provides the built-in tokens", async () => {
    const installation = installXrm();
    const resolved: unknown[] = [];
    class TokenScript implements IFormScript<Form> {
      static readonly inject = [
        Tokens.Logger,
        Tokens.FormContext,
        Tokens.ExecutionContext,
        Tokens.Translator,
        Tokens.WebApi,
        Tokens.UserSettings,
      ] as const;

      constructor(
        readonly logger: ILogger,
        formContext: Xrm.FormContext,
        executionContext: Xrm.Events.EventContext,
        translator: ITranslator,
        webApi: Xrm.WebApi,
        userSettings: Xrm.UserSettings,
      ) {
        resolved.push(
          formContext,
          executionContext.getFormContext(),
          translator.translate(account_creditLimitTooHigh.key, { max: 5 }),
          translator.translate(formRuntime_loadFailed.key),
          webApi,
          userSettings.languageId,
        );
      }
    }
    const { form, load, logger } = harness(
      [TokenScript],
      {},
      { userSettings: { languageId: 1031 } },
    );

    try {
      await load();
    } finally {
      installation.uninstall();
    }

    expect(logger.entries).toEqual([]);
    expect(resolved).toEqual([
      form,
      form,
      "Das Kreditlimit darf 5 nicht überschreiten.",
      "Die Formularskripte konnten nicht gestartet werden. Bitte wenden Sie sich an Ihren Administrator.",
      installation.xrm.WebApi,
      1031,
    ]);
  });

  it("lets services replace built-in tokens", async () => {
    class FormNameScript extends TracingScript implements IOnLoad<Form> {
      static override readonly inject = [Tokens.Logger, Trace, Tokens.UserSettings];

      constructor(
        logger: ILogger,
        trace: Trace,
        private readonly settings: Xrm.UserSettings,
      ) {
        super(logger, trace);
      }

      onLoad(): void {
        this.trace.add(this.settings.userName);
      }
    }
    const settings = { userName: "Replaced" } as Xrm.UserSettings;
    const { load, trace } = harness([FormNameScript], {
      services: [bindValue(Tokens.UserSettings, settings)],
    });

    await load();

    expect(trace.events).toEqual(["Replaced"]);
  });

  it("creates every script once per form instance, also when others inject it", async () => {
    let created = 0;
    class SharedScript extends TracingScript {
      constructor(logger: ILogger, trace: Trace) {
        super(logger, trace);
        created += 1;
      }
    }
    class UserA extends TracingScript {
      static override readonly inject = [Tokens.Logger, Trace, SharedScript];
    }
    class UserB extends TracingScript {
      static override readonly inject = [Tokens.Logger, Trace, SharedScript];
    }
    const first = harness([UserA, UserB, SharedScript]);

    await first.load();
    expect(created).toBe(1);

    // A second form instance of the same entry gets its own scripts.
    const other = harness([UserA, UserB, SharedScript]);
    await other.form.triggerLoad({ handlers: [first.onLoad] });
    expect(created).toBe(2);
  });

  it("logs the run order at debug level", async () => {
    const { load, logger } = harness([SecondScript, FirstScript]);

    await load();

    expect(logger.debugEntries).toEqual([
      {
        message: LogKeys.order,
        context: { correlationId: CORRELATION_ID, scripts: ["SecondScript", "FirstScript"] },
      },
    ]);
  });
});

describe("createFormEntry: idempotency and data loads", () => {
  it("ignores further OnLoad events of the same form instance", async () => {
    class ChangeScript extends FirstScript {
      onSave(): void {
        this.trace.add("First.onSave");
      }
    }
    const { form, load, trace } = harness([ChangeScript]);

    await load();
    await load();
    trace.events.length = 0;
    await form.triggerSave();

    expect(trace.events).toEqual(["First.onSave", "First.onDataLoad 2"]);
  });

  it("does not start twice while an asynchronous first load is still running", async () => {
    class SlowScript extends TracingScript implements IOnLoad<Form> {
      async onLoad(): Promise<void> {
        await later(undefined);
        this.trace.add("Slow.onLoad");
      }
    }
    const { load, trace } = harness([SlowScript]);

    await Promise.all([load(), load()]);

    expect(trace.events).toEqual(["Slow.onLoad"]);
  });

  it("runs onDataLoad once per later data load with its state", async () => {
    const { form, load, trace } = harness([FirstScript, SecondScript]);
    await load();
    trace.events.length = 0;

    await load(FormDataLoadState.Refresh);
    expect(trace.events).toEqual(["First.onDataLoad 3", "Second.onDataLoad 3"]);

    trace.events.length = 0;
    await form.data.refresh(false);
    expect(trace.events).toEqual(["First.onDataLoad 3", "Second.onDataLoad 3"]);
  });

  it("listens for data loads and saves when only some scripts handle them", async () => {
    class DataLoadOnly extends TracingScript implements IOnDataLoad<Form> {
      onDataLoad(): void {
        this.trace.add("onDataLoad");
      }
    }
    class SaveOnly extends TracingScript {
      onSave(): void {
        this.trace.add("onSave");
      }
    }
    const { form, load, trace } = harness([DataLoadOnly, SaveOnly]);
    await load();
    trace.events.length = 0;

    await form.triggerSave();

    expect(trace.events).toEqual(["onSave", "onDataLoad"]);
  });

  it("does not listen for data loads when no script handles them", async () => {
    class LoadOnly extends TracingScript implements IOnLoad<Form> {
      onLoad(): void {
        this.trace.add("onLoad");
      }
    }
    const { form, load } = harness([LoadOnly]);

    await load();

    expect(form.data.loadHandlers.snapshot()).toEqual([]);
    expect(form.data.entity.saveHandlers.snapshot()).toEqual([]);
    expect(form.data.entity.postSaveHandlers.snapshot()).toEqual([]);
  });

  it("isolates a failing onDataLoad handler", async () => {
    class BrokenDataLoad extends TracingScript implements IOnDataLoad<Form> {
      onDataLoad(): void {
        throw new Error("boom");
      }
    }
    const { load, logger, trace } = harness([BrokenDataLoad, FirstScript]);

    await load();

    expect(trace.events).toEqual(["First.onLoad", "First.onDataLoad 1"]);
    expect(logLines(logger, "event")).toContain(`error ${LogKeys.handlerFailed} onDataLoad`);
  });
});

describe("createFormEntry: start failures", () => {
  class CycleA extends TracingScript implements IOnLoad<Form> {
    static readonly runsAfter: readonly unknown[] = [];

    onLoad(): void {
      this.trace.add("CycleA.onLoad");
    }
  }
  class CycleB extends TracingScript {
    static readonly runsAfter = [CycleA];
  }
  (CycleA as { runsAfter: readonly unknown[] }).runsAfter = [CycleB];

  it("reports a dependency cycle through the log and a translated form notification", async () => {
    const { form, load, logger, trace } = harness([CycleA, CycleB]);

    await load();

    expect(trace.events).toEqual([]);
    expect(logger.entries).toHaveLength(1);
    expect(logger.entries[0]?.level).toBe("error");
    expect(logger.entries[0]?.message).toBe(LogKeys.loadFailed);
    const error = logger.entries[0]?.context?.["error"];
    expect(error).toBeInstanceOf(DiError);
    expect((error as DiError).key).toBe("di.cycle");
    expect(form.ui.getFormNotifications()).toEqual([
      {
        uniqueId: LOAD_NOTIFICATION_ID,
        level: "ERROR",
        message:
          "The form scripts could not be started. Please contact your administrator. (formRuntime.loadFailed)",
      },
    ]);
  });

  it("shows the notification in the language of the user", async () => {
    const { form, load } = harness([CycleA, CycleB], {}, { userSettings: { languageId: 1031 } });

    await load();

    expect(form.ui.getFormNotifications().map((notification) => notification.message)).toEqual([
      "Die Formularskripte konnten nicht gestartet werden. Bitte wenden Sie sich an Ihren Administrator. (formRuntime.loadFailed)",
    ]);
  });

  it("needs no application translations for its own messages", async () => {
    const form = accountForm();
    const onLoad = createFormEntry<Form>({
      scripts: named([CycleA, CycleB]),
      logger: new TestLogger(),
    });

    await form.triggerLoad({ handlers: [onLoad] });

    expect(form.ui.getFormNotifications()).toHaveLength(1);
  });

  it("reports a missing registration and a failing constructor the same way", async () => {
    class NeedsUnknown extends TracingScript {
      static override readonly inject = [Tokens.Logger, Trace, Tokens.PrimaryControl];
    }
    class BrokenConstructor extends TracingScript {
      constructor(logger: ILogger, trace: Trace) {
        super(logger, trace);
        throw new Error("boom");
      }
    }
    const missing = harness([NeedsUnknown]);
    const broken = harness([BrokenConstructor]);

    await missing.load();
    await broken.load();

    const missingError = missing.logger.entries[0]?.context?.["error"] as DiError;
    expect(missingError.key).toBe("di.missingRegistration");
    expect(missing.form.ui.getFormNotifications()).toHaveLength(1);
    expect(logLines(broken.logger, "error")).toEqual([`error ${LogKeys.loadFailed} Error: boom`]);
    expect(broken.form.ui.getFormNotifications()).toHaveLength(1);
  });

  it("does not retry a failed start on the next OnLoad", async () => {
    const { form, load, logger } = harness([CycleA, CycleB]);

    await load();
    await load();

    expect(logger.entries).toHaveLength(1);
    expect(form.ui.getFormNotifications()).toHaveLength(1);
  });
});

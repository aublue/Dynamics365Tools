// SPDX-License-Identifier: MIT
import { D365Error, D365Exception } from "@d365tools/errors";
import { translationKey } from "@d365tools/i18n";
import { SaveMode } from "@d365tools/xrm-fake";
import { describe, expect, it } from "vitest";
import {
  LogKeys,
  SAVE_NOTIFICATION_ID,
  Tokens,
  on,
  type FieldHandlers,
  type IOnChange,
  type IOnLoad,
  type IOnPostSave,
  type IOnSave,
  type PostSaveEventContext,
  type SaveEventContext,
} from "../src/index.ts";
import {
  Account,
  CORRELATION_ID,
  Trace,
  TracingScript,
  account_creditLimitTooHigh,
  harness,
  later,
  logLines,
  settle,
  type AccountMainFormContext,
} from "./fixtures.ts";

type Form = AccountMainFormContext;

/** A script that traces every event under its class name. */
abstract class EveryEvent
  extends TracingScript
  implements IOnLoad<Form>, IOnSave<Form>, IOnChange<Form>
{
  readonly onChange: FieldHandlers<Form> = [on([Account.Fields.Name], this.nameChanged)];

  lastSave: SaveEventContext<Form> | undefined;

  onLoad(): unknown {
    this.trace.add(`${this.constructor.name}.onLoad`);
    return undefined;
  }

  onSave(context: SaveEventContext<Form>): unknown {
    this.lastSave = context;
    this.trace.add(`${this.constructor.name}.onSave`);
    return undefined;
  }

  nameChanged(): unknown {
    this.trace.add(`${this.constructor.name}.onChange`);
    return undefined;
  }
}

describe("run order", () => {
  class Base extends EveryEvent {}
  class NeedsBase extends EveryEvent {
    static override readonly inject = [Tokens.Logger, Trace, Base];
  }
  class AfterNeedsBase extends EveryEvent {
    static readonly runsAfter = [NeedsBase];
  }
  class Independent extends EveryEvent {}

  it("follows constructor dependencies and runsAfter, then the declared order, for all events", async () => {
    const { form, load, trace } = harness([AfterNeedsBase, Independent, NeedsBase, Base]);

    await load();
    form.attribute("name").fireOnChange();
    await form.triggerSave();

    expect(trace.events).toEqual([
      "Base.onLoad",
      "NeedsBase.onLoad",
      "AfterNeedsBase.onLoad",
      "Independent.onLoad",
      "Base.onChange",
      "NeedsBase.onChange",
      "AfterNeedsBase.onChange",
      "Independent.onChange",
      "Base.onSave",
      "NeedsBase.onSave",
      "AfterNeedsBase.onSave",
      "Independent.onSave",
    ]);
  });

  it("keeps the declared order for independent scripts", async () => {
    const { load, trace } = harness([Independent, Base]);

    await load();

    expect(trace.events).toEqual(["Independent.onLoad", "Base.onLoad"]);
  });
});

describe("asynchronous handlers", () => {
  class SlowLoad extends EveryEvent {
    override async onLoad(): Promise<void> {
      await later(undefined);
      this.trace.add("SlowLoad.onLoad");
    }

    override async onSave(): Promise<void> {
      await later(undefined);
      this.trace.add("SlowLoad.onSave");
    }

    override async nameChanged(): Promise<void> {
      await later(undefined);
      this.trace.add("SlowLoad.onChange");
    }
  }
  class Fast extends EveryEvent {}

  it("awaits a handler before the next script runs", async () => {
    const { form, load, trace } = harness([SlowLoad, Fast]);

    await load();
    await form.triggerSave();
    form.attribute("name").fireOnChange();
    expect(trace.events).toEqual([
      "SlowLoad.onLoad",
      "Fast.onLoad",
      "SlowLoad.onSave",
      "Fast.onSave",
    ]);

    await later(undefined);
    await settle();
    expect(trace.events.slice(4)).toEqual(["SlowLoad.onChange", "Fast.onChange"]);
  });

  it("hands the platform a promise that covers all handlers", async () => {
    const { form, onLoad, trace } = harness([SlowLoad, Fast]);
    const results: unknown[] = [];
    form.ui.addOnLoad((context) => {
      results.push(onLoad(context));
    });

    await form.triggerLoad();
    expect(trace.events).toEqual([]);

    expect(results[0]).toBeInstanceOf(Promise);
    await results[0];
    expect(trace.events).toEqual(["SlowLoad.onLoad", "Fast.onLoad"]);
  });

  it("isolates a rejected promise", async () => {
    class Rejects extends EveryEvent {
      override async onLoad(): Promise<void> {
        await later(undefined);
        throw new Error("rejected");
      }
    }
    const { load, logger, trace } = harness([Rejects, Fast]);

    await load();

    expect(trace.events).toEqual(["Fast.onLoad"]);
    expect(logLines(logger, "error")).toEqual([`error ${LogKeys.handlerFailed} Error: rejected`]);
  });

  it("cancels a save after an awaited check", async () => {
    class AsyncCheck extends EveryEvent {
      override async onSave(context: SaveEventContext<Form>): Promise<void> {
        await later(undefined);
        context.preventDefault();
      }
    }
    const { form, load, trace } = harness([AsyncCheck, Fast]);
    await load();
    trace.events.length = 0;

    const result = await form.triggerSave();

    expect(result.defaultPrevented).toBe(true);
    expect(trace.events).toEqual([]);
  });
});

describe("error isolation", () => {
  class Failing extends EveryEvent {
    override onLoad(): never {
      throw new Error("load failed");
    }

    override nameChanged(): never {
      throw new Error("change failed");
    }
  }
  class Independent extends EveryEvent {}
  class Silent extends TracingScript {
    static readonly runsAfter = [Failing];
  }
  class DependsOnSilent extends EveryEvent {
    static override readonly inject = [Tokens.Logger, Trace, Silent];
  }
  class AfterIndependent extends EveryEvent {
    static readonly runsAfter = [Independent];
  }

  it("logs a failing handler with its script and keeps running the others", async () => {
    const { form, load, logger, trace } = harness([Failing, Independent]);

    await load();
    form.attribute("name").fireOnChange();

    expect(trace.events).toEqual(["Independent.onLoad", "Independent.onChange"]);
    expect(logger.entries).toEqual([
      {
        level: "error",
        message: LogKeys.handlerFailed,
        context: {
          correlationId: CORRELATION_ID,
          script: "Failing",
          event: "onLoad",
          error: new Error("load failed"),
        },
      },
      {
        level: "error",
        message: LogKeys.handlerFailed,
        context: {
          correlationId: CORRELATION_ID,
          script: "Failing",
          event: "onChange",
          error: new Error("change failed"),
        },
      },
    ]);
  });

  it("skips onLoad of scripts that depend on a failed script, also indirectly", async () => {
    const { load, logger, trace } = harness([
      Failing,
      Silent,
      DependsOnSilent,
      Independent,
      AfterIndependent,
    ]);

    await load();

    expect(trace.events).toEqual(["Independent.onLoad", "AfterIndependent.onLoad"]);
    expect(logger.entries.slice(1)).toEqual([
      {
        level: "warn",
        message: LogKeys.handlerSkipped,
        context: { correlationId: CORRELATION_ID, script: "DependsOnSilent", event: "onLoad" },
      },
    ]);
  });

  it("still runs other events of the dependent scripts", async () => {
    const { form, load, trace } = harness([Failing, Silent, DependsOnSilent]);
    await load();

    await form.triggerSave();

    expect(trace.events).toEqual(["Failing.onSave", "DependsOnSilent.onSave"]);
  });
});

describe("onSave", () => {
  class First extends EveryEvent {}
  class Last extends EveryEvent implements IOnPostSave<Form> {
    onPostSave(context: PostSaveEventContext<Form>): void {
      const args = context.executionContext.getEventArgs();
      this.trace.add(`Last.onPostSave ${String(args.getIsSaveSuccess())}`);
    }
  }
  const tooHigh = new D365Error(account_creditLimitTooHigh.key, { max: 100 });

  it("passes the save mode and saves when nobody objects", async () => {
    class ModeScript extends TracingScript implements IOnSave<Form> {
      onSave(context: SaveEventContext<Form>): void {
        this.trace.add(`mode ${String(context.saveMode)}`);
        this.trace.add(String(context.formContext === context.executionContext.getFormContext()));
      }
    }
    const { form, load, trace } = harness([ModeScript, Last]);
    await load();
    trace.events.length = 0;

    const result = await form.triggerSave({ saveMode: SaveMode.SaveAndClose });

    expect(result.saved).toBe(true);
    expect(trace.events).toEqual(["mode 2", "true", "Last.onSave", "Last.onPostSave true"]);
    expect(form.ui.getFormNotifications()).toEqual([]);
  });

  it("cancels with a translated notification and skips the remaining scripts", async () => {
    class Check extends TracingScript implements IOnSave<Form> {
      onSave(context: SaveEventContext<Form>): void {
        context.preventDefault(tooHigh);
      }
    }
    const { form, load, logger, trace } = harness([First, Check, Last]);
    await load();
    trace.events.length = 0;

    const result = await form.triggerSave();

    expect(result.defaultPrevented).toBe(true);
    expect(result.saved).toBe(false);
    expect(trace.events).toEqual(["First.onSave"]);
    expect(form.ui.getFormNotifications()).toEqual([
      {
        uniqueId: SAVE_NOTIFICATION_ID,
        level: "ERROR",
        message: "The credit limit must not exceed 100. (account.creditLimitTooHigh)",
      },
    ]);
    expect(logger.entries).toEqual([
      {
        level: "info",
        message: LogKeys.saveCanceled,
        context: {
          correlationId: CORRELATION_ID,
          script: "Check",
          key: "account.creditLimitTooHigh",
        },
      },
    ]);
  });

  it("cancels silently without an error and removes an old notification on the next save", async () => {
    let attempt = 0;
    class Check extends TracingScript implements IOnSave<Form> {
      onSave(context: SaveEventContext<Form>): void {
        attempt += 1;
        if (attempt === 1) {
          context.preventDefault(tooHigh);
        } else if (attempt === 2) {
          context.preventDefault();
        }
      }
    }
    const { form, load, logger } = harness([Check]);
    await load();

    await form.triggerSave();
    expect(form.ui.getFormNotifications()).toHaveLength(1);

    const second = await form.triggerSave();
    expect(second.defaultPrevented).toBe(true);
    expect(form.ui.getFormNotifications()).toEqual([]);
    expect(logger.entries[1]).toEqual({
      level: "info",
      message: LogKeys.saveCanceled,
      context: { correlationId: CORRELATION_ID, script: "Check", key: undefined },
    });

    const third = await form.triggerSave();
    expect(third.saved).toBe(true);
  });

  it("cancels the save when a handler fails, with a generic notification", async () => {
    class Broken extends TracingScript implements IOnSave<Form> {
      onSave(): never {
        throw new Error("boom");
      }
    }
    const { form, load, logger, trace } = harness([Broken, Last]);
    await load();
    trace.events.length = 0;

    const result = await form.triggerSave();

    expect(result.defaultPrevented).toBe(true);
    expect(trace.events).toEqual([]);
    expect(form.ui.getFormNotifications().map((notification) => notification.message)).toEqual([
      "The record was not saved because a form script failed. (formRuntime.saveFailed)",
    ]);
    expect(logLines(logger)).toEqual([
      `error ${LogKeys.handlerFailed} Broken`,
      `info ${LogKeys.saveCanceled} Broken`,
    ]);
    expect(logger.entries[0]?.context).toEqual({
      correlationId: CORRELATION_ID,
      script: "Broken",
      event: "onSave",
      error: new Error("boom"),
    });
  });

  it("shows the error of a thrown keyed exception, also from a rejected promise", async () => {
    class Throws extends TracingScript implements IOnSave<Form> {
      async onSave(): Promise<void> {
        await later(undefined);
        throw new D365Exception(new D365Error(translationKey("account.unknown")));
      }
    }
    const { form, load } = harness([Throws], {}, { userSettings: { languageId: 1031 } });
    await load();

    const result = await form.triggerSave();

    expect(result.defaultPrevented).toBe(true);
    expect(form.ui.getFormNotifications().map((notification) => notification.message)).toEqual([
      "account.unknown",
    ]);
  });
});

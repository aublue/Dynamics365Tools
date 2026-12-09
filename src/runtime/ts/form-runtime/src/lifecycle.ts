// SPDX-License-Identifier: MIT
import { D365Error, D365Exception, formatErrorMessage } from "@d365tools/errors";
import { LogKeys, formRuntime_saveFailed } from "./messages.ts";
import { afterwards, guard, runSequential } from "./sequence.ts";
import { logFailure, runIsolated, type Call, type FormSession, type ScriptRef } from "./session.ts";
import { formCalls, runOnLoadCalls } from "./wiring.ts";

/** Id of the form notification that explains a canceled save. */
export const SAVE_NOTIFICATION_ID = "d365tools.save";

/** Whether a script must run after one of `classes`: it injects one or lists one in `static runsAfter`. */
function dependsOn(script: ScriptRef, classes: ReadonlySet<unknown>): boolean {
  const cls = script.cls as { inject?: readonly unknown[]; runsAfter?: readonly unknown[] };
  return [cls.inject, cls.runsAfter].some((list) => list?.some((item) => classes.has(item)));
}

/**
 * Runs `onLoad` of every script in run order, each followed by its `runOnLoad` field handlers. A
 * failing script is logged and does not stop independent scripts, but scripts that depend on it
 * (directly or indirectly) are skipped.
 */
export function runLoad(session: FormSession, executionContext: Xrm.Events.EventContext): unknown {
  const calls = new Map(
    formCalls(session, "onLoad", executionContext).map((call) => [call.script, call.run]),
  );
  const broken = new Set<unknown>();
  const skip = (script: ScriptRef, hasHandler: boolean): void => {
    broken.add(script.cls);
    if (hasHandler) {
      script.instance.logger.warn(LogKeys.handlerSkipped, { script: script.name, event: "onLoad" });
    }
  };
  const load = (script: ScriptRef): unknown => {
    const run = calls.get(script);
    return guard(run ?? (() => undefined), (error) => {
      broken.add(script.cls);
      logFailure(script, "onLoad", error);
    });
  };
  const fields = (script: ScriptRef): unknown =>
    broken.has(script.cls)
      ? undefined
      : runIsolated("onChange", runOnLoadCalls(session, script, executionContext));
  return runSequential(
    session.scripts.map((script) => () => {
      if (dependsOn(script, broken)) {
        skip(script, calls.has(script));
        return undefined;
      }
      return runSequential([() => load(script), () => fields(script)]);
    }),
  );
}

/** Runs `onDataLoad` of every script with the given load state. */
export function runDataLoad(
  session: FormSession,
  executionContext: Xrm.Events.EventContext,
  dataLoadState: XrmEnum.FormDataLoadState,
): unknown {
  const calls = formCalls(session, "onDataLoad", executionContext, () => ({ dataLoadState }));
  return runIsolated("onDataLoad", calls);
}

/**
 * Handler for the platform's data OnLoad event. The load that started the form is skipped here,
 * because the entry point runs `onDataLoad` for it itself right after `onLoad` (see
 * {@link DataLoadGate}); every other data load runs `onDataLoad` exactly once.
 */
export function handleDataLoad(
  session: FormSession,
  executionContext: Xrm.Events.DataLoadEventContext,
): unknown {
  const state = executionContext.getEventArgs().getDataLoadState();
  return session.dataLoads.admit(state) ? runDataLoad(session, executionContext, state) : undefined;
}

function saveError(error: unknown): D365Error {
  return error instanceof D365Exception ? error.error : new D365Error(formRuntime_saveFailed.key);
}

/** Logs a save whose handlers took longer than the configured limit, with the time of each script. */
function warnWhenSlow(
  session: FormSession,
  durations: readonly { readonly script: string; readonly ms: number }[],
  started: number,
): void {
  const totalMs = session.clock() - started;
  if (totalMs > session.saveWarningMs) {
    session.logger.warn(LogKeys.saveSlow, {
      totalMs,
      thresholdMs: session.saveWarningMs,
      handlers: durations,
    });
  }
}

/**
 * Runs `onSave` of every script in run order. The save is canceled when a script calls
 * `preventDefault` or fails; the remaining scripts then do not run. A cancellation with an error
 * shows its translated text as a form notification, which the next save attempt removes.
 *
 * The time of every handler is measured; when all handlers together take longer than
 * `saveWarningMs`, a warning with the time per script is logged, because the platform gives
 * asynchronous save handlers only a limited time.
 */
export function runSave(
  session: FormSession,
  executionContext: Xrm.Events.SaveEventContext,
): unknown {
  const started = session.clock();
  const durations: { script: string; ms: number }[] = [];
  const args = executionContext.getEventArgs();
  const { ui } = session.formContext;
  let canceled = false;
  const cancel = (script: ScriptRef, error: D365Error | undefined): void => {
    canceled = true;
    args.preventDefault();
    script.instance.logger.info(LogKeys.saveCanceled, { script: script.name, key: error?.key });
    if (error !== undefined) {
      const text = formatErrorMessage(session.translator(), error);
      ui.setFormNotification(text, "ERROR", SAVE_NOTIFICATION_ID);
    }
  };
  const timed = ({ script, run }: Call): unknown => {
    const begin = session.clock();
    return afterwards(
      guard(run, (error) => {
        logFailure(script, "onSave", error);
        cancel(script, saveError(error));
      }),
      () => durations.push({ script: script.name, ms: session.clock() - begin }),
    );
  };
  ui.clearFormNotification(SAVE_NOTIFICATION_ID);
  const calls = formCalls(session, "onSave", executionContext, (script) => ({
    saveMode: args.getSaveMode(),
    preventDefault: (error?: D365Error) => {
      cancel(script, error);
    },
  }));
  const result = runSequential(calls.map((call) => () => (canceled ? undefined : timed(call))));
  return afterwards(result, () => {
    warnWhenSlow(session, durations, started);
  });
}

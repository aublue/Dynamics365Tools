// SPDX-License-Identifier: MIT
import { D365Error, D365Exception, formatErrorMessage } from "@d365tools/errors";
import { LogKeys, formRuntime_saveFailed } from "./messages.ts";
import { guard, runSequential } from "./sequence.ts";
import { logFailure, runIsolated, type FormSession, type ScriptRef } from "./session.ts";
import { formCalls } from "./wiring.ts";

/** Id of the form notification that explains a canceled save. */
export const SAVE_NOTIFICATION_ID = "d365tools.save";

/** `XrmEnum.FormDataLoadState.InitialLoad`; the enum itself cannot be referenced with isolated modules. */
const INITIAL_LOAD = 1;

/** Whether a script must run after one of `classes`: it injects one or lists one in `static runsAfter`. */
function dependsOn(script: ScriptRef, classes: ReadonlySet<unknown>): boolean {
  const cls = script.cls as { inject?: readonly unknown[]; runsAfter?: readonly unknown[] };
  return [cls.inject, cls.runsAfter].some((list) => list?.some((item) => classes.has(item)));
}

/**
 * Runs `onLoad` of every script in run order. A failing script is logged and does not stop
 * independent scripts, but scripts that depend on it (directly or indirectly) are skipped.
 */
export function runLoad(session: FormSession, executionContext: Xrm.Events.EventContext): unknown {
  const calls = new Map(
    formCalls(session, "onLoad", executionContext).map((call) => [call.script, call.run]),
  );
  const broken = new Set<unknown>();
  return runSequential(
    session.scripts.map((script) => () => {
      const run = calls.get(script);
      if (dependsOn(script, broken)) {
        broken.add(script.cls);
        if (run !== undefined) {
          script.instance.logger.warn(LogKeys.handlerSkipped, {
            script: script.name,
            event: "onLoad",
          });
        }
        return undefined;
      }
      return guard(run ?? (() => undefined), (error) => {
        broken.add(script.cls);
        logFailure(script, "onLoad", error);
      });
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
 * Handler for the platform's data OnLoad event. The initial load is skipped here, because the
 * entry point runs `onDataLoad` itself right after `onLoad`.
 */
export function handleDataLoad(
  session: FormSession,
  executionContext: Xrm.Events.DataLoadEventContext,
): unknown {
  const state = executionContext.getEventArgs().getDataLoadState();
  return (state as number) === INITIAL_LOAD
    ? undefined
    : runDataLoad(session, executionContext, state);
}

function saveError(error: unknown): D365Error {
  return error instanceof D365Exception ? error.error : new D365Error(formRuntime_saveFailed.key);
}

/**
 * Runs `onSave` of every script in run order. The save is canceled when a script calls
 * `preventDefault` or fails; the remaining scripts then do not run. A cancellation with an error
 * shows its translated text as a form notification, which the next save attempt removes.
 */
export function runSave(
  session: FormSession,
  executionContext: Xrm.Events.SaveEventContext,
): unknown {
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
  ui.clearFormNotification(SAVE_NOTIFICATION_ID);
  const calls = formCalls(session, "onSave", executionContext, (script) => ({
    saveMode: args.getSaveMode(),
    preventDefault: (error?: D365Error) => {
      cancel(script, error);
    },
  }));
  return runSequential(
    calls.map(
      ({ script, run }) =>
        () =>
          canceled
            ? undefined
            : guard(run, (error) => {
                logFailure(script, "onSave", error);
                cancel(script, saveError(error));
              }),
    ),
  );
}

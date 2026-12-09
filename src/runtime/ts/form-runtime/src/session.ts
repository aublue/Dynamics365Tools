// SPDX-License-Identifier: MIT
import type { Class } from "@d365tools/di";
import type { ITranslator } from "@d365tools/i18n";
import type { ILogger } from "@d365tools/logging";
import type { IFormScript } from "./form-script.ts";
import type { FormTypeBase, TypedFormContext } from "./form-types.ts";
import { LogKeys } from "./messages.ts";
import { guard, runSequential } from "./sequence.ts";

/** Form scripts seen by the loader, independent of the concrete form type. */
export type AnyFormScript = IFormScript<FormTypeBase>;

/** One script instance of a form, in run order. */
export interface ScriptRef {
  /** `scriptName` of the class, otherwise its class name; used in log entries. */
  readonly name: string;
  readonly cls: Class<unknown>;
  readonly instance: AnyFormScript;
}

/** The `FormDataLoadState` of the initial load. */
export const INITIAL_LOAD = 1;

/**
 * Decides which data OnLoad events still need an `onDataLoad` run. The entry point runs
 * `onDataLoad` itself for the load that started the form; the data OnLoad event of that same load
 * must not run it a second time. The first data event with the state the entry already handled is
 * taken to be that event; it is consumed, so every later event runs. Initial-load data events are
 * never admitted, because the entry point always handles the initial load.
 */
export class DataLoadGate {
  private handled: XrmEnum.FormDataLoadState | undefined;

  /** Records that the entry point ran `onDataLoad` for a load with this state. */
  public markHandled(state: XrmEnum.FormDataLoadState): void {
    this.handled = state;
  }

  /** Whether a data OnLoad event with this state must run `onDataLoad`. */
  public admit(state: XrmEnum.FormDataLoadState): boolean {
    const duplicate = this.handled === state;
    this.handled = undefined;
    return (state as number) !== INITIAL_LOAD && !duplicate;
  }
}

/** Everything the loader keeps for one form instance. */
export interface FormSession {
  readonly formContext: TypedFormContext<FormTypeBase>;
  /** Scripts in run order. */
  readonly scripts: readonly ScriptRef[];
  readonly logger: ILogger;
  /** Created on first use, because most form loads never show a text. */
  readonly translator: () => ITranslator;
  readonly dataLoads: DataLoadGate;
  /** Milliseconds since an arbitrary start; used to time `onSave`. */
  readonly clock: () => number;
  /** A save whose handlers take longer than this many milliseconds is logged as slow. */
  readonly saveWarningMs: number;
}

/** One handler call of one script. */
export interface Call {
  readonly script: ScriptRef;
  readonly run: () => unknown;
}

/** Writes a failed handler to the logger of its script. */
export function logFailure(script: ScriptRef, event: string, error: unknown): void {
  script.instance.logger.error(LogKeys.handlerFailed, { script: script.name, event, error });
}

/**
 * Runs the calls one after another, awaiting promises. A failing call is logged with its script
 * and does not stop the others.
 */
export function runIsolated(event: string, calls: readonly Call[]): unknown {
  return runSequential(
    calls.map(
      (call) => () =>
        guard(call.run, (error) => {
          logFailure(call.script, event, error);
        }),
    ),
  );
}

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
  /** Class name, used in log entries. */
  readonly name: string;
  readonly cls: Class<unknown>;
  readonly instance: AnyFormScript;
}

/** Everything the loader keeps for one form instance. */
export interface FormSession {
  readonly formContext: TypedFormContext<FormTypeBase>;
  /** Scripts in run order. */
  readonly scripts: readonly ScriptRef[];
  readonly logger: ILogger;
  /** Created on first use, because most form loads never show a text. */
  readonly translator: () => ITranslator;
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

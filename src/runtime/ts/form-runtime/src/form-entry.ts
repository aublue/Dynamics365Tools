// SPDX-License-Identifier: MIT
import { topologicalOrder, type Class } from "@d365tools/di";
import { D365Error, formatErrorMessage } from "@d365tools/errors";
import type { ITranslator } from "@d365tools/i18n";
import type { ILogger } from "@d365tools/logging";
import type { FormScriptClass } from "./form-script.ts";
import type { FormTypeBase } from "./form-types.ts";
import { createCorrelationId, withCorrelationId } from "./correlation.ts";
import { FieldWriter } from "./field-writer.ts";
import { handleDataLoad, runDataLoad, runLoad, runSave } from "./lifecycle.ts";
import { LogKeys, formRuntime_loadFailed } from "./messages.ts";
import { guard, runSequential } from "./sequence.ts";
import {
  bindClass,
  bindValue,
  createLogger,
  createRuntimeContainer,
  createTranslator,
  registerSelf,
  type RuntimeOptions,
  type ServiceBinding,
} from "./services.ts";
import { DataLoadGate, type AnyFormScript, type FormSession } from "./session.ts";
import { Tokens } from "./tokens.ts";
import { registerEvents } from "./wiring.ts";

/** Id of the form notification shown when the scripts could not be started. */
export const LOAD_NOTIFICATION_ID = "d365tools.load";

/** What a form entry point declares: the scripts of the form and the services they use. */
export interface FormEntryConfig<TForm extends FormTypeBase> extends RuntimeOptions {
  /**
   * Scripts of the form. They run in dependency order (a script runs after the scripts it injects
   * and after the ones in its `static runsAfter`); otherwise in the order given here.
   */
  readonly scripts: readonly FormScriptClass<TForm>[];
  /**
   * A save whose `onSave` handlers together take longer than this many milliseconds is logged as
   * a warning (`LogKeys.saveSlow`). Default {@link DEFAULT_SAVE_WARNING_MS}.
   */
  readonly saveWarningMs?: number;
  /** Source of the correlation id of a form load. Default: a random UUID. */
  readonly createCorrelationId?: () => string;
  /** Millisecond clock used to time `onSave`. Default: `performance.now()`. */
  readonly clock?: () => number;
}

/** Default for `saveWarningMs`: the platform allows asynchronous save handlers 10 seconds in total. */
export const DEFAULT_SAVE_WARNING_MS = 2000;

/**
 * The OnLoad handler to register in the form editor, with "pass execution context as first
 * parameter" enabled. Returns a promise when a script handler is asynchronous.
 */
export type FormEntry = (executionContext: Xrm.Events.LoadEventContext) => unknown;

/** The built-in registrations that exist only for form scripts. */
export function formBuiltIns(executionContext: Xrm.Events.EventContext): ServiceBinding[] {
  return [
    bindValue(Tokens.FormContext, executionContext.getFormContext()),
    bindValue(Tokens.ExecutionContext, executionContext),
    bindClass(Tokens.FieldWriter, FieldWriter),
  ];
}

function lazy<T>(create: () => T): () => T {
  let value: { readonly created: T } | undefined;
  return () => (value ??= { created: create() }).created;
}

/** `static scriptName` of a script class (survives minification), otherwise its class name. */
function scriptName(cls: Class<unknown>): string {
  return (cls as { scriptName?: string }).scriptName ?? cls.name;
}

function createSession(
  config: FormEntryConfig<FormTypeBase>,
  executionContext: Xrm.Events.LoadEventContext,
  logger: ILogger,
  translator: () => ITranslator,
): FormSession {
  const container = createRuntimeContainer(
    config,
    logger,
    () => executionContext.getContext(),
    formBuiltIns(executionContext),
  );
  const classes = topologicalOrder(config.scripts);
  const scripts = classes.map((cls) => {
    registerSelf(container, cls);
    return { name: scriptName(cls), cls, instance: container.resolve(cls) as AnyFormScript };
  });
  logger.debug(LogKeys.order, { scripts: scripts.map((script) => script.name) });
  return {
    formContext: executionContext.getFormContext(),
    scripts,
    logger,
    translator,
    dataLoads: new DataLoadGate(),
    clock: config.clock ?? (() => performance.now()),
    saveWarningMs: config.saveWarningMs ?? DEFAULT_SAVE_WARNING_MS,
  };
}

function start(session: FormSession, executionContext: Xrm.Events.LoadEventContext): unknown {
  const { data } = session.formContext;
  registerEvents(session);
  if (session.scripts.some((script) => script.instance.onSave !== undefined)) {
    data.entity.addOnSave((context: Xrm.Events.SaveEventContext) => runSave(session, context));
  }
  if (session.scripts.some((script) => script.instance.onDataLoad !== undefined)) {
    data.addOnLoad((context) => handleDataLoad(session, context));
  }
  const state = executionContext.getEventArgs().getDataLoadState();
  session.dataLoads.markHandled(state);
  return runSequential([
    () => runLoad(session, executionContext),
    () => runDataLoad(session, executionContext, state),
  ]);
}

/**
 * Logs a failed start and tells the user. Nothing in here may throw, because the error would
 * reach the platform: when the translation fails, the message key is shown instead of the text,
 * and a failing notification is only logged.
 */
function reportStartFailure(
  formContext: Xrm.FormContext,
  logger: ILogger,
  translator: () => ITranslator,
  error: unknown,
): void {
  logger.error(LogKeys.loadFailed, { error });
  const loadFailed = new D365Error(formRuntime_loadFailed.key);
  let text: string = formRuntime_loadFailed.key;
  guard(
    () => {
      text = formatErrorMessage(translator(), loadFailed);
    },
    (translationError) => {
      logger.warn(LogKeys.notificationFailed, { error: translationError });
    },
  );
  guard(
    () => formContext.ui.setFormNotification(text, "ERROR", LOAD_NOTIFICATION_ID),
    (notificationError) => {
      logger.warn(LogKeys.notificationFailed, { error: notificationError });
    },
  );
}

/**
 * Creates the single OnLoad handler of a form. On the first call for a form instance it creates
 * the scripts through dependency injection, registers all their handlers and runs `onLoad`, then
 * `onDataLoad`. Further calls for the same form instance (the platform raises OnLoad again after a
 * save or a refresh) do nothing, so handlers are never registered twice; those data loads reach
 * `onDataLoad` through the data OnLoad event.
 *
 * A failure while starting is logged and shown as a form notification; the form stays usable.
 * Every form load gets a correlation id, which is added to the context of every log entry of the
 * scripts and the runtime.
 *
 * Asynchronous `onLoad` and `onSave` handlers are awaited by the platform only when the app
 * settings "Async onload handler" and "Async save handler" are enabled. Without them a save is
 * not delayed and cannot be canceled after the first `await`.
 */
export function createFormEntry<TForm extends FormTypeBase>(
  config: FormEntryConfig<TForm>,
): FormEntry {
  const options = config as unknown as FormEntryConfig<FormTypeBase>;
  const started = new WeakSet<Xrm.FormContext>();
  return (executionContext) => {
    const formContext = executionContext.getFormContext();
    if (started.has(formContext)) {
      return undefined;
    }
    started.add(formContext);
    const correlationId = (options.createCorrelationId ?? createCorrelationId)();
    const logger = withCorrelationId(createLogger(options), correlationId);
    const translator = lazy(() =>
      createTranslator(options, () => executionContext.getContext().userSettings),
    );
    return guard(
      () => start(createSession(options, executionContext, logger, translator), executionContext),
      (error) => {
        reportStartFailure(formContext, logger, translator, error);
      },
    );
  };
}

// SPDX-License-Identifier: MIT
import { topologicalOrder, type Class } from "@d365tools/di";
import { D365Error, formatErrorMessage } from "@d365tools/errors";
import type { ITranslator } from "@d365tools/i18n";
import type { ILogger } from "@d365tools/logging";
import type { IFormScript } from "./form-script.ts";
import type { FormTypeBase } from "./form-types.ts";
import { handleDataLoad, runDataLoad, runLoad, runSave } from "./lifecycle.ts";
import { LogKeys, formRuntime_loadFailed } from "./messages.ts";
import { guard, runSequential } from "./sequence.ts";
import {
  bindValue,
  createLogger,
  createRuntimeContainer,
  createTranslator,
  registerSelf,
  type RuntimeOptions,
  type ServiceBinding,
} from "./services.ts";
import type { AnyFormScript, FormSession } from "./session.ts";
import { Tokens } from "./tokens.ts";
import { registerEvents } from "./wiring.ts";

/** Id of the form notification shown when the scripts could not be started. */
export const LOAD_NOTIFICATION_ID = "d365tools.load";

/** A form script class for the form `TForm`. */
export type FormScriptClass<TForm extends FormTypeBase> = Class<IFormScript<TForm>>;

/** What a form entry point declares: the scripts of the form and the services they use. */
export interface FormEntryConfig<TForm extends FormTypeBase> extends RuntimeOptions {
  /**
   * Scripts of the form. They run in dependency order (a script runs after the scripts it injects
   * and after the ones in its `static runsAfter`); otherwise in the order given here.
   */
  readonly scripts: readonly FormScriptClass<TForm>[];
}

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
  ];
}

function lazy<T>(create: () => T): () => T {
  let value: { readonly created: T } | undefined;
  return () => (value ??= { created: create() }).created;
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
    return { name: cls.name, cls, instance: container.resolve(cls) as AnyFormScript };
  });
  logger.debug(LogKeys.order, { scripts: scripts.map((script) => script.name) });
  return { formContext: executionContext.getFormContext(), scripts, logger, translator };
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
  return runSequential([
    () => runLoad(session, executionContext),
    () => runDataLoad(session, executionContext, state),
  ]);
}

/**
 * Creates the single OnLoad handler of a form. On the first call for a form instance it creates
 * the scripts through dependency injection, registers all their handlers and runs `onLoad`, then
 * `onDataLoad`. Further calls for the same form instance (the platform raises OnLoad again after a
 * save or a refresh) do nothing, so handlers are never registered twice; those data loads reach
 * `onDataLoad` through the data OnLoad event.
 *
 * A failure while starting is logged and shown as a form notification; the form stays usable.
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
    const logger = createLogger(options);
    const translator = lazy(() =>
      createTranslator(options, () => executionContext.getContext().userSettings),
    );
    return guard(
      () => start(createSession(options, executionContext, logger, translator), executionContext),
      (error) => {
        logger.error(LogKeys.loadFailed, { error });
        const text = formatErrorMessage(translator(), new D365Error(formRuntime_loadFailed.key));
        formContext.ui.setFormNotification(text, "ERROR", LOAD_NOTIFICATION_ID);
      },
    );
  };
}

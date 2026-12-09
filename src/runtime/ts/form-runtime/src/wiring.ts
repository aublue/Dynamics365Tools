// SPDX-License-Identifier: MIT
import type { HandlerEntry } from "./form-script.ts";
import { LogKeys } from "./messages.ts";
import {
  runIsolated,
  type AnyFormScript,
  type Call,
  type FormSession,
  type ScriptRef,
} from "./session.ts";

type PlatformHandler = (executionContext: Xrm.Events.EventContext) => unknown;
type AnyEntry = HandlerEntry<string, unknown>;

/** Platform registration of the events that belong to the form as a whole. */
const FORM_EVENTS = {
  onPostSave: (form, handler) => {
    form.data.entity.addOnPostSave(handler);
  },
  onPreStageChange: (form, handler) => {
    form.data.process.addOnPreStageChange(handler);
  },
  onStageChange: (form, handler) => {
    form.data.process.addOnStageChange(handler);
  },
  onStageSelected: (form, handler) => {
    form.data.process.addOnStageSelected(handler);
  },
  onPreProcessStatusChange: (form, handler) => {
    form.data.process.addOnPreProcessStatusChange(handler);
  },
  onProcessStatusChange: (form, handler) => {
    form.data.process.addOnProcessStatusChange(handler);
  },
} satisfies Partial<
  Record<keyof AnyFormScript, (form: Xrm.FormContext, handler: PlatformHandler) => void>
>;

interface ElementEvent<TElement> {
  /** Looks the part up; null when the form does not have it. */
  readonly find: (form: Xrm.FormContext, name: string) => TElement | null;
  readonly add: (element: TElement, handler: PlatformHandler) => void;
}

function control<TControl extends Xrm.Controls.Control>(
  add: (control: TControl, handler: PlatformHandler) => void,
): ElementEvent<TControl> {
  return { find: (form, name) => form.getControl<TControl>(name), add };
}

/** Platform registration of the events that belong to a named part of the form. */
const ELEMENT_EVENTS = {
  onChange: {
    find: (form, name) => form.getAttribute(name),
    add: (attribute, handler) => {
      attribute.addOnChange(handler);
    },
  } satisfies ElementEvent<Xrm.Attributes.Attribute>,
  onPreSearch: control<Xrm.Controls.LookupControl>((lookup, handler) => {
    lookup.addPreSearch(handler);
  }),
  onLookupTagClick: control<Xrm.Controls.LookupControl>((lookup, handler) => {
    lookup.addOnLookupTagClick(handler);
  }),
  onOutputChange: control<Xrm.Controls.StandardControl>((standard, handler) => {
    standard.addOnOutputChange(handler);
  }),
  onSubgridLoad: control<Xrm.Controls.GridControl>((grid, handler) => {
    grid.addOnLoad(handler);
  }),
  onTabStateChange: {
    find: (form, name) => form.ui.tabs.get(name) ?? null,
    add: (tab, handler) => {
      tab.addTabStateChange(handler);
    },
  } satisfies ElementEvent<Xrm.Controls.Tab>,
} satisfies Partial<Record<keyof AnyFormScript, unknown>>;

type FormEventName = keyof typeof FORM_EVENTS;
type ElementEventName = keyof typeof ELEMENT_EVENTS;
type Method = (this: AnyFormScript, context: unknown, ...params: unknown[]) => unknown;

/**
 * Calls of a form-level handler for every script that implements it, in run order. `extra` is
 * added to the context each handler receives.
 */
export function formCalls(
  session: FormSession,
  event: FormEventName | "onLoad" | "onDataLoad" | "onSave",
  executionContext: Xrm.Events.EventContext,
  extra?: (script: ScriptRef) => object,
): Call[] {
  return session.scripts.flatMap((script) => {
    const method = script.instance[event] as Method | undefined;
    if (method === undefined) {
      return [];
    }
    const context = (): object => ({
      formContext: session.formContext,
      executionContext,
      ...extra?.(script),
    });
    return [{ script, run: () => method.call(script.instance, context()) }];
  });
}

function registerFormEvent(session: FormSession, event: FormEventName): void {
  if (session.scripts.some((script) => script.instance[event] !== undefined)) {
    FORM_EVENTS[event](session.formContext, (executionContext) =>
      runIsolated(event, formCalls(session, event, executionContext)),
    );
  }
}

/** A handler list entry bound to its script. */
interface Binding {
  readonly script: ScriptRef;
  /** Calls the handler with the script as `this`, the context and the entry's `params`. */
  readonly invoke: (context: object) => unknown;
}

/**
 * Binds the handler of a list entry to its script explicitly. Lists name unbound methods
 * (`this.updateDescription`), so the loader, not the list, decides what `this` is.
 */
function bindEntry(script: ScriptRef, entry: AnyEntry): Binding {
  const handler = (entry.handler as Method).bind(script.instance);
  const params = entry.params ?? [];
  return { script, invoke: (context) => handler(context, ...params) };
}

/** Handler list entries of all scripts per part name, in run order, then list order. */
function bindingsByName(session: FormSession, event: ElementEventName): Map<string, Binding[]> {
  const byName = new Map<string, Binding[]>();
  for (const script of session.scripts) {
    for (const entry of (script.instance[event] ?? []) as readonly AnyEntry[]) {
      const binding = bindEntry(script, entry);
      for (const name of entry.fields) {
        byName.set(name, [...(byName.get(name) ?? []), binding]);
      }
    }
  }
  return byName;
}

function elementContext(
  session: FormSession,
  executionContext: Xrm.Events.EventContext,
  name: string,
  element: unknown,
): object {
  return { formContext: session.formContext, executionContext, name, element };
}

/**
 * Calls of the `onChange` entries of a script that are flagged `runOnLoad`: one per column that
 * exists on the form, in list order. Missing columns were already reported at registration.
 */
export function runOnLoadCalls(
  session: FormSession,
  script: ScriptRef,
  executionContext: Xrm.Events.EventContext,
): Call[] {
  const { find } = ELEMENT_EVENTS.onChange;
  return ((script.instance.onChange ?? []) as readonly AnyEntry[])
    .filter((entry) => entry.runOnLoad === true)
    .flatMap((entry) => {
      const binding = bindEntry(script, entry);
      return entry.fields.flatMap((name) => {
        const element = find(session.formContext, name);
        return element === null
          ? []
          : [
              {
                script,
                run: () => binding.invoke(elementContext(session, executionContext, name, element)),
              },
            ];
      });
    });
}

function registerElementEvent(session: FormSession, event: ElementEventName): void {
  const { find, add } = ELEMENT_EVENTS[event] as ElementEvent<unknown>;
  for (const [name, bindings] of bindingsByName(session, event)) {
    const element = find(session.formContext, name);
    if (element === null) {
      session.logger.warn(LogKeys.elementMissing, { event, name });
      continue;
    }
    add(element, (executionContext) =>
      runIsolated(
        event,
        bindings.map(({ script, invoke }) => ({
          script,
          run: () => invoke(elementContext(session, executionContext, name, element)),
        })),
      ),
    );
  }
}

/**
 * Registers one platform handler per event (and per named part) that at least one script handles.
 * Events nobody handles are not touched, so a form without a business process never accesses it.
 */
export function registerEvents(session: FormSession): void {
  for (const event of Object.keys(FORM_EVENTS) as FormEventName[]) {
    registerFormEvent(session, event);
  }
  for (const event of Object.keys(ELEMENT_EVENTS) as ElementEventName[]) {
    registerElementEvent(session, event);
  }
}

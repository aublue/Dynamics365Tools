// SPDX-License-Identifier: MIT
import { randomUUID } from "node:crypto";
import { FakeAttribute } from "./attribute.ts";
import { FakeControl, type FakeControlBase } from "./control.ts";
import { FakeEntity } from "./entity.ts";
import { FormDataLoadState, FormType, SaveMode } from "./enums.ts";
import { XrmFakeError } from "./errors.ts";
import { FakeLoadEventArgs, FakePostSaveEventArgs, FakeSaveEventArgs } from "./event-args.ts";
import { AsyncTimeoutSwitch, FakeEventContext, HandlerList, runAsync, runSync } from "./events.ts";
import { createGlobalContext } from "./global-context.ts";
import { FakeGridControl } from "./grid-control.ts";
import { createProcessManager, type FakeProcessFlow } from "./process.ts";
import { XrmFakePromise } from "./promise.ts";
import type { ControlSpec, FormSpec, TabSpec } from "./spec.ts";
import { FakeSection, FakeTab, type TabHost } from "./tab.ts";
import { FakeUi, type LoadHandler } from "./ui.ts";

/** Documented limit for promises returned by OnLoad and OnSave handlers. */
export const DEFAULT_ASYNC_TIMEOUT_MS = 10_000;

type Selector<T> = string | number | Xrm.Collection.MatchingDelegate<T> | undefined;

/** Options for {@link FakeFormContext.triggerLoad}. */
export interface TriggerLoadOptions {
  /** Handlers registered in the form editor; they run before handlers added through `ui.addOnLoad`. */
  readonly handlers?: readonly LoadHandler[];
  /** Defaults to initial load (1). */
  readonly dataLoadState?: XrmEnum.FormDataLoadState;
}

/** Outcome of a load trigger. */
export interface LoadResult {
  /** Names of handlers whose promise did not settle within the async limit. */
  readonly timedOutHandlers: readonly string[];
}

/** Options for {@link FakeFormContext.triggerSave}. */
export interface TriggerSaveOptions {
  /** Defaults to Save (1). */
  readonly saveMode?: XrmEnum.SaveMode;
}

/** Outcome of a save trigger. */
export interface SaveResult extends LoadResult {
  /** True when an OnSave handler called `preventDefault()` (or failed after `preventDefaultOnError()`). */
  readonly defaultPrevented: boolean;
  /** True when the record was saved: not prevented, no handler timed out and no failure was injected. */
  readonly saved: boolean;
  /** Error of a handler that failed after `preventDefaultOnError()` was called. */
  readonly handlerError?: unknown;
}

interface HandlerOutcome {
  readonly timedOutHandlers: readonly string[];
  readonly handlerError?: unknown;
}

/** Lets parts reach the form while it is still being built. */
class FormHost implements TabHost {
  public constructor(private readonly form: FakeFormContext) {}

  public get formContext(): Xrm.FormContext {
    return this.form;
  }

  public get globalContext(): Xrm.GlobalContext {
    return this.form.globalContext;
  }

  public get entity(): FakeEntity {
    return this.form.data.entity;
  }

  public get ui(): FakeUi {
    return this.form.ui;
  }
}

/** Fake `formContext.data`. */
export class FakeData implements Xrm.Data {
  public readonly loadHandlers = new HandlerList<Xrm.Events.DataLoadEventHandler>();

  public constructor(
    public readonly entity: FakeEntity,
    public readonly process: FakeProcessFlow,
    private readonly saveForm: (saveMode: XrmEnum.SaveMode) => XrmFakePromise<undefined>,
    private readonly refreshForm: (save: boolean) => XrmFakePromise<undefined>,
  ) {}

  public get attributes(): FakeEntity["attributes"] {
    return this.entity.attributes;
  }

  public addOnLoad(handler: Xrm.Events.DataLoadEventHandler): void {
    this.loadHandlers.add(handler);
  }

  public removeOnLoad(handler: Xrm.Events.ContextSensitiveHandler): void {
    this.loadHandlers.remove(handler);
  }

  public getIsDirty(): boolean {
    return this.entity.getIsDirty();
  }

  public isValid(): boolean {
    return this.entity.isValid();
  }

  public save(saveOptions?: Xrm.SaveOptions): XrmFakePromise<undefined> {
    return this.saveForm(saveOptions?.saveMode ?? SaveMode.Save);
  }

  public refresh(save: boolean): XrmFakePromise<undefined> {
    return this.refreshForm(save);
  }
}

/**
 * In-memory form context built from a {@link FormSpec}. Besides the client API members it offers
 * test helpers to trigger form events and to reach the fake parts with their full types.
 */
export class FakeFormContext implements Xrm.FormContext {
  public readonly data: FakeData;
  public readonly ui: FakeUi;
  public readonly globalContext: Xrm.GlobalContext;
  private readonly host: TabHost;
  private readonly asyncTimeoutMs: number;
  private formType: XrmEnum.FormType;
  private pendingSaveFailure: object | undefined;

  public constructor(spec: FormSpec) {
    this.globalContext = createGlobalContext(spec);
    this.asyncTimeoutMs = spec.asyncTimeoutMs ?? DEFAULT_ASYNC_TIMEOUT_MS;
    this.formType = spec.formType ?? (spec.id === undefined ? FormType.Create : FormType.Update);
    this.host = new FormHost(this);
    this.data = this.createData(spec);
    this.ui = new FakeUi(() => this.formType, spec.forms);
    this.build(spec);
  }

  private createData(spec: FormSpec): FakeData {
    const entity = new FakeEntity(spec.entityName, spec.id, spec.primaryAttribute, (mode) =>
      this.save(mode),
    );
    return new FakeData(
      entity,
      createProcessManager(this.host, spec.process, spec.entityName),
      (mode) => this.save(mode),
      (save) => this.refresh(save),
    );
  }

  private build(spec: FormSpec): void {
    for (const [name, attributeSpec] of Object.entries(spec.attributes ?? {})) {
      this.data.attributes.add(new FakeAttribute(name, attributeSpec, this.host));
    }
    const controls = this.buildControls(spec.controls ?? {});
    for (const [name, tabSpec] of Object.entries(spec.tabs ?? {})) {
      this.ui.tabs.add(this.buildTab(name, tabSpec, controls));
    }
  }

  // eslint-disable-next-line @typescript-eslint/no-unnecessary-type-parameters -- mirrors the client API declaration
  public getAttribute<T extends Xrm.Attributes.Attribute = Xrm.Attributes.Attribute>(
    attributeNameOrIndex: string | number,
  ): T | null;
  public getAttribute(
    delegateFunction?: Xrm.Collection.MatchingDelegate<Xrm.Attributes.Attribute>,
  ): Xrm.Attributes.Attribute[];
  public getAttribute<T extends Xrm.Attributes.Attribute>(
    delegateFunction?: Xrm.Collection.MatchingDelegate<Xrm.Attributes.Attribute>,
  ): T[];
  public getAttribute(
    selector?: Selector<FakeAttribute>,
  ): Xrm.Attributes.Attribute | Xrm.Attributes.Attribute[] | null {
    return this.data.attributes.find(selector);
  }

  // eslint-disable-next-line @typescript-eslint/no-unnecessary-type-parameters -- mirrors the client API declaration
  public getControl<T extends Xrm.Controls.Control>(controlNameOrIndex: string | number): T | null;
  public getControl(controlNameOrIndex: string | number): Xrm.Controls.Control | null;
  public getControl(
    delegateFunction?: Xrm.Collection.MatchingDelegate<Xrm.Controls.Control>,
  ): Xrm.Controls.Control[];
  public getControl<T extends Xrm.Controls.Control>(
    delegateFunction?: Xrm.Collection.MatchingDelegate<Xrm.Controls.Control>,
  ): T[];
  public getControl(
    selector?: Selector<Xrm.Controls.Control>,
  ): Xrm.Controls.Control | Xrm.Controls.Control[] | null {
    return this.ui.controls.find(selector);
  }

  /** The fake column with its full type; throws when the form has no such column. */
  public attribute(name: string): FakeAttribute {
    return this.data.attributes.get(name) ?? this.missing("attribute", name);
  }

  /** The fake field control with its full type; throws when missing or not a field control. */
  public control(name: string): FakeControl {
    const control = this.ui.controls.get(name);
    return control instanceof FakeControl ? control : this.missing("field control", name);
  }

  /** The fake subgrid control; throws when missing or not a subgrid. */
  public gridControl(name: string): FakeGridControl {
    const control = this.ui.controls.get(name);
    return control instanceof FakeGridControl ? control : this.missing("subgrid control", name);
  }

  /** The fake tab; throws when missing. */
  public tab(name: string): FakeTab {
    return this.ui.tabs.get(name) ?? this.missing("tab", name);
  }

  /** The fake section of a tab; throws when missing. */
  public section(tabName: string, sectionName: string): FakeSection {
    return this.tab(tabName).sections.get(sectionName) ?? this.missing("section", sectionName);
  }

  /**
   * Simulates the form loading: runs `options.handlers` (the form editor registrations), then the
   * handlers added through `ui.addOnLoad`, then `data.addOnLoad`, then `ui.addLoaded`.
   */
  public async triggerLoad(options: TriggerLoadOptions = {}): Promise<LoadResult> {
    const state = options.dataLoadState ?? FormDataLoadState.InitialLoad;
    const timeoutSwitch = new AsyncTimeoutSwitch();
    const context = new FakeEventContext(
      this.host,
      this.data.entity,
      new FakeLoadEventArgs(state, timeoutSwitch),
    );
    const handlers = [...(options.handlers ?? []), ...this.ui.loadHandlers.snapshot()];
    const timedOut = await runAsync(handlers, context, this.asyncTimeoutMs, timeoutSwitch);
    this.runDataLoad(state);
    const loaded = this.ui.loadedHandlers.snapshot();
    timedOut.push(...(await runAsync(loaded, context, this.asyncTimeoutMs, timeoutSwitch)));
    return { timedOutHandlers: timedOut };
  }

  /**
   * Simulates a save: runs the OnSave handlers and, unless the save is canceled, marks all columns
   * as saved, gives a new record its id, runs the OnPostSave and data OnLoad handlers.
   * A handler that does not settle within the async limit cancels the save.
   */
  public async triggerSave(options: TriggerSaveOptions = {}): Promise<SaveResult> {
    const timeoutSwitch = new AsyncTimeoutSwitch();
    const args = new FakeSaveEventArgs(options.saveMode ?? SaveMode.Save, timeoutSwitch);
    const outcome = await this.runSaveHandlers(args, timeoutSwitch);
    const defaultPrevented = args.isDefaultPrevented() || "handlerError" in outcome;
    const canceled = defaultPrevented || outcome.timedOutHandlers.length > 0;
    const saved = !canceled && this.commit();
    return { ...outcome, defaultPrevented, saved };
  }

  /** Makes the next save that reaches the server fail with the given error details. */
  public failNextSave(
    errorInfo: object = { errorCode: -2147220891, message: "Save failed." },
  ): void {
    this.pendingSaveFailure = errorInfo;
  }

  private async runSaveHandlers(
    args: FakeSaveEventArgs,
    timeoutSwitch: AsyncTimeoutSwitch,
  ): Promise<HandlerOutcome> {
    const context = new FakeEventContext(this.host, this.data.entity, args);
    const handlers = this.data.entity.saveHandlers.snapshot();
    try {
      return {
        timedOutHandlers: await runAsync(handlers, context, this.asyncTimeoutMs, timeoutSwitch),
      };
    } catch (error: unknown) {
      if (!args.isPreventedOnError()) {
        throw error;
      }
      return { timedOutHandlers: [], handlerError: error };
    }
  }

  private commit(): boolean {
    const failure = this.pendingSaveFailure;
    this.pendingSaveFailure = undefined;
    const entity = this.data.entity;
    if (failure === undefined) {
      entity.attributes.forEach((attribute) => {
        attribute.markSaved();
      });
      if (entity.getId() === "") {
        entity.assignId(randomUUID());
      }
      this.formType = FormType.Update;
    }
    const args = new FakePostSaveEventArgs(entity.getEntityReference(), failure ?? null);
    runSync(entity.postSaveHandlers.snapshot(), new FakeEventContext(this.host, entity, args));
    if (failure === undefined) {
      this.runDataLoad(FormDataLoadState.Save);
    }
    return failure === undefined;
  }

  private runDataLoad(state: XrmEnum.FormDataLoadState): void {
    const args: Xrm.Events.DataLoadEventArguments = { getDataLoadState: () => state };
    runSync(
      this.data.loadHandlers.snapshot(),
      new FakeEventContext(this.host, this.data.entity, args),
    );
  }

  private save(saveMode: XrmEnum.SaveMode): XrmFakePromise<undefined> {
    return XrmFakePromise.from(
      this.triggerSave({ saveMode }).then((result) => {
        if (!result.saved) {
          throw new XrmFakeError("The save was canceled or failed.");
        }
        return undefined;
      }),
    );
  }

  private refresh(save: boolean): XrmFakePromise<undefined> {
    const saved = save ? this.save(SaveMode.Save) : XrmFakePromise.resolve(undefined);
    return saved.then(() => {
      this.runDataLoad(FormDataLoadState.Refresh);
      return undefined;
    });
  }

  private buildControls(
    specs: Readonly<Record<string, ControlSpec>>,
  ): Map<string, FakeControlBase> {
    const controls = new Map<string, FakeControlBase>();
    for (const [name, spec] of Object.entries(specs)) {
      controls.set(name, this.createControl(name, spec));
    }
    this.data.attributes.forEach((attribute) => {
      if (!controls.has(attribute.getName())) {
        controls.set(
          attribute.getName(),
          this.createControl(attribute.getName(), { attribute: attribute.getName() }),
        );
      }
    });
    controls.forEach((control) => {
      this.ui.controls.add(control);
    });
    return controls;
  }

  private createControl(name: string, spec: ControlSpec): FakeControlBase {
    if (spec.type === "subgrid") {
      return new FakeGridControl(name, spec.entityName ?? "", this.host, spec);
    }
    const attribute = this.attribute(spec.attribute);
    const control = new FakeControl(name, attribute, this.host, spec);
    attribute.controls.add(control);
    return control;
  }

  private buildTab(
    name: string,
    spec: TabSpec,
    controls: ReadonlyMap<string, FakeControlBase>,
  ): FakeTab {
    const tab = new FakeTab(name, this.host, spec);
    for (const [sectionName, sectionSpec] of Object.entries(spec.sections ?? {})) {
      const placed = (sectionSpec.controls ?? []).map(
        (controlName) => controls.get(controlName) ?? this.missing("control", controlName),
      );
      tab.sections.add(new FakeSection(sectionName, tab, sectionSpec, placed));
    }
    return tab;
  }

  private missing(kind: string, name: string): never {
    throw new XrmFakeError(`The fake form has no ${kind} named '${name}'.`);
  }
}

/** Builds an in-memory form context from a declarative description. */
export function createFormContext(spec: FormSpec): FakeFormContext {
  return new FakeFormContext(spec);
}

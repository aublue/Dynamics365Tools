// SPDX-License-Identifier: MIT
import { FakeItemCollection, byId } from "./collection.ts";
import { XrmFakeError, partialFake } from "./errors.ts";
import { FakeEventContext, HandlerList, runSync, type EventHost } from "./events.ts";
import type { ProcessSpec, ProcessStageSpec } from "./spec.ts";

type Direction = Xrm.ProcessFlow.StageChangeDirection;
type ProcessStatus = Xrm.ProcessFlow.ProcessStatus;

/** What the process manager needs from its form. */
export interface ProcessHost extends EventHost {
  readonly entity: Xrm.Entity;
}

/** Outcome of a pre-event trigger. */
export interface PreEventResult {
  /** True when a handler called `preventDefault()`. */
  readonly defaultPrevented: boolean;
}

/** Options of the stage events. */
export interface StageEventOptions {
  /** Id of the stage the event is about. Defaults to the active stage. */
  readonly stage?: string;
  /** Defaults to "Next". */
  readonly direction?: Direction;
}

/** Options of the process status events. */
export interface StatusEventOptions {
  /** Defaults to "finished". */
  readonly status?: ProcessStatus;
}

class FakeStage implements Xrm.ProcessFlow.Stage {
  public constructor(
    private readonly spec: ProcessStageSpec,
    private readonly entityName: string,
    private readonly isActive: () => boolean,
  ) {}

  public getCategory(): { getValue(): XrmEnum.StageCategory } {
    return { getValue: () => this.spec.category ?? 0 };
  }

  public getEntityName(): string {
    return this.spec.entityName ?? this.entityName;
  }

  public getId(): string {
    return this.spec.id;
  }

  public getName(): string {
    return this.spec.name;
  }

  public getStatus(): Xrm.ProcessFlow.StageStatus {
    return this.isActive() ? "active" : "inactive";
  }

  public getSteps(): Xrm.Collection.ItemCollection<Xrm.ProcessFlow.Step> {
    return new FakeItemCollection<Xrm.ProcessFlow.Step>(() => "");
  }
}

class FakeProcess implements Xrm.ProcessFlow.Process {
  public constructor(
    private readonly spec: ProcessSpec,
    private readonly stages: FakeItemCollection<Xrm.ProcessFlow.Stage>,
    private readonly status: () => ProcessStatus,
  ) {}

  public getId(): string {
    return this.spec.id;
  }

  public getName(): string {
    return this.spec.name;
  }

  public getStatus(): ProcessStatus {
    return this.status();
  }

  public getStages(): Xrm.Collection.ItemCollection<Xrm.ProcessFlow.Stage> {
    return this.stages;
  }

  public isRendered(): boolean {
    return true;
  }
}

/**
 * Fake of `formContext.data.process`: the active process with its stages, the registration of the
 * five business process events and helpers to trigger them. Other members throw a clear error when
 * called. A form without a process spec has no active process and no stages.
 */
export class FakeProcessManager {
  public readonly preStageChangeHandlers = new HandlerList<Xrm.Events.StageChangeEventHandler>();
  public readonly stageChangeHandlers = new HandlerList<Xrm.Events.StageChangeEventHandler>();
  public readonly stageSelectedHandlers = new HandlerList<Xrm.Events.StageSelectedEventHandler>();
  public readonly preStatusChangeHandlers =
    new HandlerList<Xrm.Events.ProcessStatusChangeHandler>();
  public readonly statusChangeHandlers = new HandlerList<Xrm.Events.ProcessStatusChangeHandler>();
  private readonly stages: FakeItemCollection<Xrm.ProcessFlow.Stage>;
  private readonly process: FakeProcess | undefined;
  private activeId: string | undefined;
  private selectedId: string | undefined;
  private status: ProcessStatus;

  public constructor(
    private readonly host: ProcessHost,
    spec: ProcessSpec | undefined,
    entityName: string,
  ) {
    const stages = spec?.stages ?? [];
    this.activeId = spec?.activeStage ?? stages[0]?.id;
    this.selectedId = this.activeId;
    this.status = spec?.status ?? "active";
    this.stages = new FakeItemCollection<Xrm.ProcessFlow.Stage>(
      byId,
      stages.map((stage) => new FakeStage(stage, entityName, () => stage.id === this.activeId)),
    );
    this.process = this.createProcess(spec);
  }

  private createProcess(spec: ProcessSpec | undefined): FakeProcess | undefined {
    return spec === undefined ? undefined : new FakeProcess(spec, this.stages, () => this.status);
  }

  public getActiveProcess(): Xrm.ProcessFlow.Process {
    return this.process ?? this.missing("active process");
  }

  public getActiveStage(): Xrm.ProcessFlow.Stage {
    return this.stage(this.activeId);
  }

  public getSelectedStage(): Xrm.ProcessFlow.Stage {
    return this.stage(this.selectedId);
  }

  public addOnPreStageChange(handler: Xrm.Events.StageChangeEventHandler): void {
    this.preStageChangeHandlers.add(handler);
  }

  public removeOnPreStageChange(handler: Xrm.Events.StageChangeEventHandler): void {
    this.preStageChangeHandlers.remove(handler);
  }

  public addOnStageChange(handler: Xrm.Events.StageChangeEventHandler): void {
    this.stageChangeHandlers.add(handler);
  }

  public removeOnStageChange(handler: Xrm.Events.StageChangeEventHandler): void {
    this.stageChangeHandlers.remove(handler);
  }

  public addOnStageSelected(handler: Xrm.Events.ContextSensitiveHandler): void {
    this.stageSelectedHandlers.add(handler);
  }

  public removeOnStageSelected(handler: Xrm.Events.StageSelectedEventHandler): void {
    this.stageSelectedHandlers.remove(handler);
  }

  public addOnPreProcessStatusChange(handler: Xrm.Events.ProcessStatusChangeHandler): void {
    this.preStatusChangeHandlers.add(handler);
  }

  public removeOnPreProcessStatusChange(handler: Xrm.Events.ProcessStatusChangeHandler): void {
    this.preStatusChangeHandlers.remove(handler);
  }

  public addOnProcessStatusChange(handler: Xrm.Events.ProcessStatusChangeHandler): void {
    this.statusChangeHandlers.add(handler);
  }

  public removeOnProcessStatusChange(handler: Xrm.Events.ProcessStatusChangeHandler): void {
    this.statusChangeHandlers.remove(handler);
  }

  /** Raises PreStageChange. The active stage does not change. */
  public triggerPreStageChange(options: StageEventOptions = {}): PreEventResult {
    return this.raiseStageChange(this.preStageChangeHandlers, options);
  }

  /** Makes the stage active (the given one, or the active one) and raises StageChange. */
  public triggerStageChange(options: StageEventOptions = {}): void {
    this.activeId = this.stage(options.stage ?? this.activeId).getId();
    this.raiseStageChange(this.stageChangeHandlers, options);
  }

  /** Selects the stage and raises StageSelected. */
  public triggerStageSelected(stage: string): void {
    this.selectedId = this.stage(stage).getId();
    const args: Xrm.Events.StageSelectedEventArguments = { getStage: () => this.stage(stage) };
    runSync(this.stageSelectedHandlers.snapshot(), this.context(args));
  }

  /** Raises PreProcessStatusChange. The status of the process does not change. */
  public triggerPreProcessStatusChange(options: StatusEventOptions = {}): PreEventResult {
    return this.raiseStatusChange(this.preStatusChangeHandlers, options.status ?? "finished");
  }

  /** Sets the status of the process and raises ProcessStatusChange. */
  public triggerProcessStatusChange(options: StatusEventOptions = {}): void {
    this.status = options.status ?? "finished";
    this.raiseStatusChange(this.statusChangeHandlers, this.status);
  }

  private raiseStageChange(
    handlers: HandlerList<Xrm.Events.StageChangeEventHandler>,
    options: StageEventOptions,
  ): PreEventResult {
    let prevented = false;
    const stage = options.stage ?? this.activeId;
    const args: Xrm.Events.StageChangeEventArguments = {
      getDirection: () => options.direction ?? "Next",
      getStage: () => this.stage(stage),
      preventDefault: () => {
        prevented = true;
      },
    };
    runSync(handlers.snapshot(), this.context(args));
    return { defaultPrevented: prevented };
  }

  private raiseStatusChange(
    handlers: HandlerList<Xrm.Events.ProcessStatusChangeHandler>,
    status: ProcessStatus,
  ): PreEventResult {
    let prevented = false;
    const args: Xrm.Events.ProcessStatusChangedEventArguments = {
      getStage: () => this.stage(this.activeId),
      getStatus: () => status,
      preventDefault: () => {
        prevented = true;
      },
    };
    runSync(handlers.snapshot(), this.context(args));
    return { defaultPrevented: prevented };
  }

  private context<TArgs extends object>(
    args: TArgs,
  ): FakeEventContext<TArgs> & {
    getEventArgs(): TArgs;
  } {
    return new FakeEventContext(this.host, this.host.entity, args);
  }

  private stage(id: string | undefined): Xrm.ProcessFlow.Stage {
    const stage = id === undefined ? null : this.stages.get(id);
    return stage ?? this.missing(`stage '${id ?? ""}'`);
  }

  private missing(what: string): never {
    throw new XrmFakeError(`The fake form has no ${what}; give the form spec a \`process\`.`);
  }
}

/** The process manager as the form exposes it: helpers plus the client API; the rest throws. */
export type FakeProcessFlow = FakeProcessManager & Xrm.ProcessFlow.ProcessManager;

/** Creates the process manager of a form. */
export function createProcessManager(
  host: ProcessHost,
  spec: ProcessSpec | undefined,
  entityName: string,
): FakeProcessFlow {
  return partialFake<FakeProcessFlow>(
    "formContext.data.process",
    new FakeProcessManager(host, spec, entityName),
  );
}

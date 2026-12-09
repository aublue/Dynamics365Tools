// SPDX-License-Identifier: MIT
import { FakeItemCollection, byName } from "./collection.ts";
import type { FakeControlBase } from "./control.ts";
import { FakeEventContext, HandlerList, runSync, type EventHost } from "./events.ts";
import type { SectionSpec, TabSpec } from "./spec.ts";

/** What a tab needs from its form. */
export interface TabHost extends EventHost {
  readonly ui: Xrm.Ui;
  readonly entity: Xrm.Entity;
}

/** Fake form section. */
export class FakeSection implements Xrm.Controls.Section {
  public readonly controls = new FakeItemCollection<Xrm.Controls.Control>(byName);
  private visible: boolean;
  private label: string;

  public constructor(
    private readonly name: string,
    private readonly tab: FakeTab,
    spec: SectionSpec,
    controls: readonly FakeControlBase[],
  ) {
    this.visible = spec.visible ?? true;
    this.label = spec.label ?? name;
    for (const control of controls) {
      this.controls.add(control);
      control.placeIn(this);
    }
  }

  public getName(): string {
    return this.name;
  }

  public getParent(): Xrm.Controls.Tab {
    return this.tab;
  }

  public getVisible(): boolean {
    return this.visible;
  }

  public setVisible(visible: boolean): void {
    this.visible = visible;
  }

  public getLabel(): string {
    return this.label;
  }

  public setLabel(label: string): void {
    this.label = label;
  }
}

/** Fake form tab. Changing the display state fires TabStateChange like the client does. */
export class FakeTab implements Xrm.Controls.Tab {
  public readonly sections = new FakeItemCollection<FakeSection>(byName);
  private readonly stateChangeHandlers = new HandlerList<Xrm.Events.ContextSensitiveHandler>();
  private visible: boolean;
  private label: string;
  private displayState: Xrm.DisplayState;
  private focused = false;

  public constructor(
    private readonly name: string,
    private readonly host: TabHost,
    spec: TabSpec,
  ) {
    this.visible = spec.visible ?? true;
    this.label = spec.label ?? name;
    this.displayState = spec.displayState ?? "expanded";
  }

  public getName(): string {
    return this.name;
  }

  public getParent(): Xrm.Ui {
    return this.host.ui;
  }

  public getVisible(): boolean {
    return this.visible;
  }

  public setVisible(visible: boolean): void {
    this.visible = visible;
  }

  public getLabel(): string {
    return this.label;
  }

  public setLabel(label: string): void {
    this.label = label;
  }

  public setFocus(): void {
    this.focused = true;
  }

  /** Whether `setFocus()` was called. */
  public hasFocus(): boolean {
    return this.focused;
  }

  public getDisplayState(): Xrm.DisplayState {
    return this.displayState;
  }

  /** Changes the display state; TabStateChange fires only when the state actually changes. */
  public setDisplayState(displayState: Xrm.DisplayState): void {
    if (displayState !== this.displayState) {
      this.displayState = displayState;
      this.triggerTabStateChange();
    }
  }

  public addTabStateChange(handler: Xrm.Events.ContextSensitiveHandler): void {
    this.stateChangeHandlers.add(handler);
  }

  public removeTabStateChange(handler: Xrm.Events.ContextSensitiveHandler): void {
    this.stateChangeHandlers.remove(handler);
  }

  /** Runs the TabStateChange handlers without changing the display state. */
  public triggerTabStateChange(): void {
    runSync(
      this.stateChangeHandlers.snapshot(),
      new FakeEventContext(this.host, this.host.entity, null),
    );
  }
}

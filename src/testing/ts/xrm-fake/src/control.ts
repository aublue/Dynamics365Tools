// SPDX-License-Identifier: MIT
import type { FakeAttribute } from "./attribute.ts";
import { XrmFakeError } from "./errors.ts";
import { FakeEventContext, HandlerList, runSync, type EventHost } from "./events.ts";

/** A notification shown on a control, as recorded by the fake. */
export interface ControlNotification {
  readonly uniqueId: string;
  readonly messages: readonly string[];
  readonly level: Xrm.Controls.NotificationLevel;
  readonly actions?: readonly Xrm.Controls.ControlNotificationAction[];
}

/** A filter added through `addCustomFilter`. */
export interface LookupFilter {
  readonly filter: string;
  readonly entityLogicalName?: string;
}

/** A view added through `addCustomView`. */
export interface LookupView {
  readonly viewId: string;
  readonly entityName: string;
  readonly viewDisplayName: string;
  readonly fetchXml: string;
  readonly layoutXml: string;
  readonly isDefault: boolean;
}

/** State and members shared by field and subgrid controls. */
export abstract class FakeControlBase implements Xrm.Controls.Control {
  private section: Xrm.Controls.Section | undefined;
  private visible: boolean;
  private label: string;

  protected constructor(
    private readonly name: string,
    protected readonly host: EventHost,
    options: { readonly label?: string; readonly visible?: boolean },
  ) {
    this.label = options.label ?? name;
    this.visible = options.visible ?? true;
  }

  public abstract getControlType(): Xrm.Controls.ControlType;

  public getName(): string {
    return this.name;
  }

  public getParent(): Xrm.Controls.Section {
    if (this.section === undefined) {
      throw new XrmFakeError(
        `Control '${this.name}' is not placed in any section of the fake form.`,
      );
    }
    return this.section;
  }

  /** Called by the form builder when the control is placed in a section. */
  public placeIn(section: Xrm.Controls.Section): void {
    this.section = section;
  }

  public getLabel(): string {
    return this.label;
  }

  public setLabel(label: string): void {
    this.label = label;
  }

  public getVisible(): boolean {
    return this.visible;
  }

  public setVisible(visible: boolean): void {
    this.visible = visible;
  }
}

/**
 * Fake field control. It offers the members of standard, lookup, option set and date controls;
 * members that do not fit the bound column type throw an {@link XrmFakeError}.
 */
export class FakeControl extends FakeControlBase implements Xrm.Controls.StandardControl {
  private disabled: boolean;
  private focused = false;
  private showTime: boolean;
  private readonly notifications = new Map<string, ControlNotification>();
  private readonly outputChangeHandlers = new HandlerList<Xrm.Events.ContextSensitiveHandler>();
  private readonly preSearchHandlers = new HandlerList<Xrm.Events.ContextSensitiveHandler>();
  private readonly tagClickHandlers = new HandlerList<Xrm.Events.LookupTagClickHandler>();
  private customFilters: LookupFilter[] = [];
  private readonly customViews: LookupView[] = [];
  private defaultView = "";
  private entityTypes: string[];
  private options: Xrm.OptionSetValue[] | undefined;

  public constructor(
    name: string,
    private readonly attribute: FakeAttribute,
    host: EventHost,
    options: { readonly label?: string; readonly visible?: boolean; readonly disabled?: boolean },
  ) {
    super(name, host, options);
    this.disabled = options.disabled ?? false;
    this.showTime =
      attribute.getAttributeType() === "datetime" && attribute.getFormat() === "datetime";
    this.entityTypes = attribute.getAttributeType() === "lookup" ? [...attribute.getTargets()] : [];
  }

  public getControlType(): Xrm.Controls.ControlType {
    const type = this.attribute.getAttributeType();
    if (type === "lookup") {
      return "lookup";
    }
    return type === "optionset" || type === "multiselectoptionset" ? "optionset" : "standard";
  }

  // eslint-disable-next-line @typescript-eslint/no-unnecessary-type-parameters -- mirrors the client API declaration
  public getAttribute<T extends Xrm.Attributes.Attribute = FakeAttribute>(): T {
    return this.attribute as unknown as T;
  }

  public getDisabled(): boolean {
    return this.disabled;
  }

  public setDisabled(disabled: boolean): void {
    this.disabled = disabled;
  }

  public setFocus(): void {
    this.focused = true;
  }

  /** Whether `setFocus()` was called. */
  public hasFocus(): boolean {
    return this.focused;
  }

  public setNotification(message: string, uniqueId: string): boolean {
    this.notifications.set(uniqueId, { uniqueId, messages: [message], level: "ERROR" });
    return true;
  }

  public addNotification(notification: Xrm.Controls.AddControlNotificationOptions): void {
    const { uniqueId, messages, notificationLevel = "ERROR", actions } = notification;
    this.notifications.set(
      uniqueId,
      actions === undefined
        ? { uniqueId, messages, level: notificationLevel }
        : { uniqueId, messages, level: notificationLevel, actions },
    );
  }

  /** Removes one notification, or all of them when no id is given. */
  public clearNotification(uniqueId?: string): boolean {
    if (uniqueId === undefined) {
      this.notifications.clear();
      return true;
    }
    return this.notifications.delete(uniqueId);
  }

  /** Notifications currently shown on the control. */
  public getNotifications(): readonly ControlNotification[] {
    return [...this.notifications.values()];
  }

  public addOnOutputChange(handler: Xrm.Events.ContextSensitiveHandler): void {
    this.outputChangeHandlers.add(handler);
  }

  public removeOnOutputChange(handler: Xrm.Events.ContextSensitiveHandler): void {
    this.outputChangeHandlers.remove(handler);
  }

  public getOutputs(): Record<string, Xrm.Controls.FieldControlOutput> {
    return {};
  }

  /** Runs the OnOutputChange handlers. */
  public triggerOutputChange(): void {
    runSync(this.outputChangeHandlers.snapshot(), new FakeEventContext(this.host, this, null));
  }

  public getShowTime(): boolean {
    this.requireType("getShowTime", "datetime");
    return this.showTime;
  }

  public setShowTime(showTime: boolean): void {
    this.requireType("setShowTime", "datetime");
    this.showTime = showTime;
  }

  public addPreSearch(handler: Xrm.Events.ContextSensitiveHandler): void {
    this.requireType("addPreSearch", "lookup");
    this.preSearchHandlers.add(handler);
  }

  public removePreSearch(handler: Xrm.Events.ContextSensitiveHandler): void {
    this.preSearchHandlers.remove(handler);
  }

  public addCustomFilter(filter: string, entityLogicalName?: string): void {
    this.requireType("addCustomFilter", "lookup");
    this.customFilters.push(
      entityLogicalName === undefined ? { filter } : { filter, entityLogicalName },
    );
  }

  /**
   * Simulates the user opening the lookup search: discards filters from an earlier search, runs the
   * PreSearch handlers and returns the filters they added.
   */
  public triggerPreSearch(): readonly LookupFilter[] {
    this.requireType("triggerPreSearch", "lookup");
    this.customFilters = [];
    runSync(this.preSearchHandlers.snapshot(), new FakeEventContext(this.host, this, null));
    return this.getCustomFilters();
  }

  /** Filters added since the last `triggerPreSearch()`. */
  public getCustomFilters(): readonly LookupFilter[] {
    return [...this.customFilters];
  }

  public addCustomView(
    viewId: string,
    entityName: string,
    viewDisplayName: string,
    fetchXml: string,
    layoutXml: string,
    isDefault: boolean,
  ): void {
    this.requireType("addCustomView", "lookup");
    this.customViews.push({ viewId, entityName, viewDisplayName, fetchXml, layoutXml, isDefault });
  }

  public getCustomViews(): readonly LookupView[] {
    return [...this.customViews];
  }

  public getDefaultView(): string {
    return this.defaultView;
  }

  public setDefaultView(viewGuid: string): void {
    this.defaultView = viewGuid;
  }

  public getEntityTypes(): string[] {
    this.requireType("getEntityTypes", "lookup");
    return [...this.entityTypes];
  }

  public setEntityTypes(entityLogicalNames: string[]): void {
    this.requireType("setEntityTypes", "lookup");
    this.entityTypes = [...entityLogicalNames];
  }

  public addOnLookupTagClick(handler: Xrm.Events.LookupTagClickHandler): void {
    this.tagClickHandlers.add(handler);
  }

  public removeOnLookupTagClick(handler: Xrm.Events.LookupTagClickHandler): void {
    this.tagClickHandlers.remove(handler);
  }

  /**
   * Simulates a click on a lookup tag. Returns true when a handler called `preventDefault()`.
   */
  public triggerLookupTagClick(tag: Xrm.LookupValue): boolean {
    this.requireType("triggerLookupTagClick", "lookup");
    let prevented = false;
    const args: Xrm.Events.LookupTagClickEventArguments = {
      getTagValue: () => ({ ...tag, fieldName: this.attribute.getName() }),
      preventDefault: () => {
        prevented = true;
      },
      isDefaultPrevented: () => prevented,
    };
    runSync(this.tagClickHandlers.snapshot(), new FakeEventContext(this.host, this, args));
    return prevented;
  }

  /** Options currently offered by the control (initially all options of the column). */
  public getOptions(): Xrm.OptionSetValue[] {
    return this.optionState().map((option) => ({ ...option }));
  }

  public addOption(option: Xrm.OptionSetValue, index?: number): void {
    const options = this.optionState();
    options.splice(index ?? options.length, 0, { ...option });
  }

  public removeOption(value: number): void {
    this.options = this.optionState().filter((option) => option.value !== value);
  }

  public clearOptions(): void {
    this.optionState();
    this.options = [];
  }

  private optionState(): Xrm.OptionSetValue[] {
    this.options ??= this.attribute.getOptions();
    return this.options;
  }

  private requireType(member: string, type: Xrm.Attributes.AttributeType): void {
    if (this.attribute.getAttributeType() !== type) {
      throw new XrmFakeError(
        `${member} is only available on ${type} controls; '${this.getName()}' is bound to a ${this.attribute.getAttributeType()} column.`,
      );
    }
  }
}

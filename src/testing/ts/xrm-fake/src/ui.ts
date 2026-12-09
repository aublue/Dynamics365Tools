// SPDX-License-Identifier: MIT
import { FakeItemCollection, byId, byName } from "./collection.ts";
import { XrmFakeError, partialFake } from "./errors.ts";
import { HandlerList } from "./events.ts";
import type { FormItemSpec } from "./spec.ts";
import type { FakeTab } from "./tab.ts";

/** OnLoad handler; accepts both the synchronous and the async client API handler types. */
export type LoadHandler = (context: Xrm.Events.LoadEventContextAsync) => unknown;

/** A form-level notification, as recorded by the fake. */
export interface FormNotification {
  readonly uniqueId: string;
  readonly message: string;
  readonly level: Xrm.FormNotificationLevel;
}

const DEFAULT_FORMS: readonly FormItemSpec[] = [
  { id: "00000000-0000-0000-0000-00000000f0f0", label: "Information" },
];

/** Form selector stub. `navigate()` on an item is recorded instead of opening another form. */
export class FakeFormSelector implements Xrm.Controls.FormSelector {
  public readonly items: FakeItemCollection<Xrm.Controls.FormItem>;
  private readonly navigations: string[] = [];

  public constructor(forms: readonly FormItemSpec[] = DEFAULT_FORMS) {
    this.items = new FakeItemCollection(
      byId,
      forms.map((form) => this.createItem(form)),
    );
  }

  public getCurrentItem(): Xrm.Controls.FormItem {
    const [current] = this.items.toArray();
    if (current === undefined) {
      throw new XrmFakeError("The fake form selector has no forms.");
    }
    return current;
  }

  /** Ids of the forms `navigate()` was called for, in call order. */
  public getNavigations(): readonly string[] {
    return [...this.navigations];
  }

  private createItem(form: FormItemSpec): Xrm.Controls.FormItem {
    let visible = form.visible ?? true;
    return {
      getId: () => form.id,
      getLabel: () => form.label,
      getVisible: () => visible,
      setVisible: (value) => {
        visible = value;
      },
      navigate: () => {
        this.navigations.push(form.id);
      },
    };
  }
}

interface VisibilityState {
  readonly getVisible: () => boolean;
  readonly setVisible: (value: boolean) => void;
}

function visibilityState(): VisibilityState {
  let visible = true;
  return {
    getVisible: () => visible,
    setVisible: (value) => {
      visible = value;
    },
  };
}

function createHeaderSection(): Xrm.Controls.HeaderSection {
  const body = visibilityState();
  const commandBar = visibilityState();
  const tabNavigator = visibilityState();
  return {
    getBodyVisible: body.getVisible,
    setBodyVisible: body.setVisible,
    getCommandBarVisible: commandBar.getVisible,
    setCommandBarVisible: commandBar.setVisible,
    getTabNavigatorVisible: tabNavigator.getVisible,
    setTabNavigatorVisible: tabNavigator.setVisible,
  };
}

function createProcessControl(): Xrm.Controls.ProcessControl {
  let displayState: Xrm.DisplayState = "expanded";
  return partialFake<Xrm.Controls.ProcessControl>("formContext.ui.process", {
    ...visibilityState(),
    getDisplayState: () => displayState,
    setDisplayState: (value) => {
      displayState = value;
    },
  });
}

/** Fake `formContext.ui`. */
export class FakeUi implements Xrm.Ui {
  public readonly controls = new FakeItemCollection<Xrm.Controls.Control>(byName);
  public readonly tabs = new FakeItemCollection<FakeTab>(byName);
  public readonly quickForms = new FakeItemCollection<Xrm.Controls.QuickFormControl>(byName);
  public readonly navigation: Xrm.Controls.Navigation = {
    items: new FakeItemCollection<Xrm.Controls.NavigationItem>(byId),
  };
  public readonly formSelector: FakeFormSelector;
  public readonly headerSection = createHeaderSection();
  public readonly footerSection: Xrm.Controls.FooterSection = visibilityState();
  public readonly process = createProcessControl();
  public readonly loadHandlers = new HandlerList<LoadHandler>();
  public readonly loadedHandlers = new HandlerList<LoadHandler>();
  private readonly notifications = new Map<string, FormNotification>();
  private closed = false;
  private ribbonRefreshes = 0;
  private formEntityName: string | undefined;

  public constructor(
    private readonly formType: () => XrmEnum.FormType,
    forms?: readonly FormItemSpec[],
  ) {
    this.formSelector = new FakeFormSelector(forms);
  }

  public getFormType(): XrmEnum.FormType {
    return this.formType();
  }

  public addOnLoad(handler: LoadHandler): void {
    this.loadHandlers.add(handler);
  }

  public removeOnLoad(handler: LoadHandler): void {
    this.loadHandlers.remove(handler);
  }

  public addLoaded(handler: LoadHandler): void {
    this.loadedHandlers.add(handler);
  }

  public removeLoaded(handler: LoadHandler): void {
    this.loadedHandlers.remove(handler);
  }

  public setFormNotification(
    message: string,
    level: Xrm.FormNotificationLevel,
    uniqueId: string,
  ): boolean {
    this.notifications.set(uniqueId, { uniqueId, message, level });
    return true;
  }

  public clearFormNotification(uniqueId: string): boolean {
    return this.notifications.delete(uniqueId);
  }

  /** Form notifications currently shown. */
  public getFormNotifications(): readonly FormNotification[] {
    return [...this.notifications.values()];
  }

  public close(): void {
    this.closed = true;
  }

  /** Whether `close()` was called. */
  public isClosed(): boolean {
    return this.closed;
  }

  public getViewPortHeight(): number {
    return 1080;
  }

  public getViewPortWidth(): number {
    return 1920;
  }

  public refreshRibbon(): void {
    this.ribbonRefreshes += 1;
  }

  /** Number of `refreshRibbon()` calls. */
  public get ribbonRefreshCount(): number {
    return this.ribbonRefreshes;
  }

  public setFormEntityName(name: string): void {
    this.formEntityName = name;
  }

  /** Name passed to `setFormEntityName`, if any. */
  public getFormEntityName(): string | undefined {
    return this.formEntityName;
  }
}

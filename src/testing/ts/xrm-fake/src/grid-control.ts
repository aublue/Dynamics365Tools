// SPDX-License-Identifier: MIT
import { FakeItemCollection } from "./collection.ts";
import { GRID_CONTEXT_FORM_RELATED } from "./enums.ts";
import { unsupported } from "./errors.ts";
import { FakeControlBase } from "./control.ts";
import { FakeEventContext, HandlerList, runSync, type EventHost } from "./events.ts";

/**
 * Subgrid stub: records refreshes, runs OnLoad handlers on demand and reports an empty grid.
 * View selector, relationship and URL members throw.
 */
export class FakeGridControl extends FakeControlBase implements Xrm.Controls.GridControl {
  private readonly loadHandlers = new HandlerList<Xrm.Events.GridControl.LoadEventHandler>();
  private refreshes = 0;
  private ribbonRefreshes = 0;

  public constructor(
    name: string,
    private readonly entityName: string,
    host: EventHost,
    options: { readonly label?: string; readonly visible?: boolean },
  ) {
    super(name, host, options);
  }

  public getControlType(): Xrm.Controls.ControlType {
    return "subgrid";
  }

  public addOnLoad(handler: Xrm.Events.GridControl.LoadEventHandler): void {
    this.loadHandlers.add(handler);
  }

  public removeOnLoad(handler: () => void): void {
    this.loadHandlers.remove(handler);
  }

  /** Simulates the subgrid finishing a load: runs the OnLoad handlers. */
  public triggerLoad(): void {
    runSync(this.loadHandlers.snapshot(), new FakeEventContext(this.host, this, null));
  }

  public refresh(): void {
    this.refreshes += 1;
  }

  /** Number of `refresh()` calls. */
  public get refreshCount(): number {
    return this.refreshes;
  }

  public refreshRibbon(): void {
    this.ribbonRefreshes += 1;
  }

  /** Number of `refreshRibbon()` calls. */
  public get ribbonRefreshCount(): number {
    return this.ribbonRefreshes;
  }

  public getContextType(): XrmEnum.GridControlContext {
    return GRID_CONTEXT_FORM_RELATED;
  }

  public getEntityName(): string {
    return this.entityName;
  }

  public getFetchXml(): string {
    return "";
  }

  public getGrid(): Xrm.Controls.Grid {
    const empty = (): FakeItemCollection<Xrm.Controls.Grid.GridRow> =>
      new FakeItemCollection((row) => row.data.entity.getId());
    return { getRows: empty, getSelectedRows: empty, getTotalRecordCount: () => 0 };
  }

  public getRelationship(): Xrm.Controls.GridRelationship {
    return unsupported(`${this.getName()}.getRelationship`);
  }

  public getUrl(): string {
    return unsupported(`${this.getName()}.getUrl`);
  }

  public getViewSelector(): Xrm.Controls.ViewSelector {
    return unsupported(`${this.getName()}.getViewSelector`);
  }

  public openRelatedGrid(): void {
    unsupported(`${this.getName()}.openRelatedGrid`);
  }
}

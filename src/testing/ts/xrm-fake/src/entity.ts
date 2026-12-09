// SPDX-License-Identifier: MIT
import type { FakeAttribute } from "./attribute.ts";
import { FakeItemCollection, byName } from "./collection.ts";
import { SaveMode } from "./enums.ts";
import { unsupported } from "./errors.ts";
import { HandlerList } from "./events.ts";
import type { XrmFakePromise } from "./promise.ts";
import { formatFormId } from "./values.ts";

/** OnSave handler; accepts both the synchronous and the async client API handler types. */
export type SaveHandler = (context: Xrm.Events.SaveEventContextAsync) => unknown;

function toSaveMode(entitySaveMode: Xrm.EntitySaveMode | undefined): XrmEnum.SaveMode {
  if (entitySaveMode === "saveandclose") {
    return SaveMode.SaveAndClose;
  }
  return entitySaveMode === "saveandnew" ? SaveMode.SaveAndNew : SaveMode.Save;
}

/** Fake `formContext.data.entity`. The record id changes when a create form is saved. */
export class FakeEntity implements Xrm.Entity {
  public readonly attributes = new FakeItemCollection<FakeAttribute>(byName);
  public readonly saveHandlers = new HandlerList<SaveHandler>();
  public readonly postSaveHandlers = new HandlerList<Xrm.Events.PostSaveEventHandler>();
  private id: string;

  public constructor(
    private readonly entityName: string,
    id: string | undefined,
    private readonly primaryAttribute: string | undefined,
    private readonly saveForm: (saveMode: XrmEnum.SaveMode) => XrmFakePromise<undefined>,
  ) {
    this.id = id === undefined ? "" : formatFormId(id);
  }

  public getEntityName(): string {
    return this.entityName;
  }

  /** Record id as `{GUID}` in upper case, or an empty string on an unsaved create form. */
  public getId(): string {
    return this.id;
  }

  /** Called by the save pipeline when a new record gets its id. */
  public assignId(id: string): void {
    this.id = formatFormId(id);
  }

  public getEntityReference(): Xrm.LookupValue {
    return { id: this.id, entityType: this.entityName, name: this.getPrimaryAttributeValue() };
  }

  public getPrimaryAttributeValue(): string {
    const attribute =
      this.primaryAttribute === undefined ? null : this.attributes.get(this.primaryAttribute);
    const value = attribute?.getValue() ?? null;
    return typeof value === "string" ? value : "";
  }

  public getIsDirty(): boolean {
    return this.attributes.toArray().some((attribute) => attribute.getIsDirty());
  }

  /** False when any column was marked invalid through `setIsValid(false)`. */
  public isValid(): boolean {
    return this.attributes.toArray().every((attribute) => attribute.getValidity().isValid);
  }

  public getDataXml(): string {
    return unsupported("formContext.data.entity.getDataXml");
  }

  public addOnSave(handler: SaveHandler): void {
    this.saveHandlers.add(handler);
  }

  public removeOnSave(handler: SaveHandler): void {
    this.saveHandlers.remove(handler);
  }

  public addOnPostSave(handler: Xrm.Events.PostSaveEventHandler): void {
    this.postSaveHandlers.add(handler);
  }

  public removeOnPostSave(handler: Xrm.Events.PostSaveEventHandler): void {
    this.postSaveHandlers.remove(handler);
  }

  /**
   * Saves through the fake save pipeline. Resolves when saved, rejects when the save was canceled.
   */
  // eslint-disable-next-line @typescript-eslint/no-misused-promises -- returns the save promise so tests can await the save; code typed against the client API sees void
  public save(saveMode?: Xrm.EntitySaveMode): XrmFakePromise<undefined> {
    return this.saveForm(toSaveMode(saveMode));
  }
}

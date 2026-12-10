// SPDX-License-Identifier: MIT
import { FakeWebApi } from "@d365tools/xrm-fake";

type Entity = ComponentFramework.WebApi.Entity;
type LookupValue = ComponentFramework.LookupValue;

/**
 * `context.webAPI` over the in-memory store of the Xrm fake. Records, call log, failure injection and
 * the supported query subset are those of `FakeWebApi`; reach them through {@link FakeContextWebApi.store}.
 * Results are native promises, and a page never has a next link (`nextLink` is an empty string).
 */
export class FakeContextWebApi implements ComponentFramework.WebApi {
  public constructor(public readonly store: FakeWebApi = new FakeWebApi()) {}

  public async createRecord(entityType: string, data: Entity): Promise<LookupValue> {
    const { id } = await this.store.createRecord(entityType, data);
    return { entityType, id };
  }

  public async updateRecord(entityType: string, id: string, data: Entity): Promise<LookupValue> {
    const result = await this.store.updateRecord(entityType, id, data);
    return { entityType, id: result.id };
  }

  public async deleteRecord(entityType: string, id: string): Promise<LookupValue> {
    return { entityType, id: await this.store.deleteRecord(entityType, id) };
  }

  public async retrieveRecord(entityType: string, id: string, options?: string): Promise<Entity> {
    return await this.store.retrieveRecord<Entity>(entityType, id, options);
  }

  public async retrieveMultipleRecords(
    entityType: string,
    options?: string,
    maxPageSize?: number,
  ): Promise<ComponentFramework.WebApi.RetrieveMultipleResponse> {
    const result = await this.store.retrieveMultipleRecords<Entity>(
      entityType,
      options,
      maxPageSize,
    );
    return { entities: result.entities, nextLink: "" };
  }
}

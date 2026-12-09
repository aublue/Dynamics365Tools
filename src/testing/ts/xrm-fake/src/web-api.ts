// SPDX-License-Identifier: MIT
import { randomUUID } from "node:crypto";
import { unsupported } from "./errors.ts";
import { XrmFakePromise } from "./promise.ts";
import { matchesFilter, parseQuery, project } from "./query.ts";
import { normalizeId } from "./values.ts";

/** Operations whose calls are counted and that can be made to fail. */
export type WebApiOperation =
  | "createRecord"
  | "retrieveRecord"
  | "retrieveMultipleRecords"
  | "updateRecord"
  | "deleteRecord"
  | "execute"
  | "executeMultiple";

/** A recorded call. */
export interface WebApiCall {
  readonly operation: WebApiOperation;
  readonly entityName?: string;
  readonly id?: string;
  readonly options?: string;
  readonly data?: Readonly<Record<string, unknown>>;
}

type StoredRecord = Record<string, unknown>;

/** Error the fake Web API rejects with; it carries the `errorCode` of the client API error object. */
export class XrmWebApiError extends Error implements Xrm.ErrorResponse {
  public override readonly name = "XrmWebApiError";

  public constructor(
    message: string,
    public readonly errorCode: number,
  ) {
    super(message);
  }
}

/** Error code Dataverse reports for a missing record. */
export const RECORD_NOT_FOUND = -2147220969;
/** Error code Dataverse reports for a duplicate primary key. */
export const DUPLICATE_RECORD = -2147220937;
const INJECTED_FAILURE = -2147220970;

function primaryKeyOf(entityName: string): string {
  return `${entityName}id`;
}

/**
 * In-memory `Xrm.WebApi`. Records are plain objects keyed by `<entity>id`. Every call is counted and
 * logged; failures can be injected per operation. See the package README for the supported query subset.
 */
export class FakeWebApi implements Xrm.WebApi, Xrm.WebApiOnline {
  public readonly online: Xrm.WebApiOnline = this;
  public readonly offline: Xrm.WebApiOffline = this;
  private readonly tables = new Map<string, Map<string, StoredRecord>>();
  private readonly failures = new Map<WebApiOperation, Error[]>();
  private readonly log: WebApiCall[] = [];

  /** Seeds a record without counting a call. Returns its id (generated when the record has none). */
  public addRecord(entityName: string, record: Readonly<StoredRecord>): string {
    const key = primaryKeyOf(entityName);
    const given = record[key];
    const id = normalizeId(typeof given === "string" ? given : randomUUID());
    this.table(entityName).set(id, { ...structuredClone(record), [key]: id });
    return id;
  }

  /** A copy of a stored record, or undefined. */
  public getRecord(entityName: string, id: string): StoredRecord | undefined {
    // structuredClone(undefined) is undefined, which is the result for a missing record.
    return structuredClone(this.table(entityName).get(normalizeId(id)));
  }

  /** Copies of all stored records of a table. */
  public getRecords(entityName: string): StoredRecord[] {
    return [...this.table(entityName).values()].map((record) => structuredClone(record));
  }

  /** All calls in order. */
  public get calls(): readonly WebApiCall[] {
    return [...this.log];
  }

  /** Number of calls of one operation. */
  public callCount(operation: WebApiOperation): number {
    return this.log.filter((call) => call.operation === operation).length;
  }

  /** Makes the next call of the operation reject with the given error. Calls queue up. */
  public failNext(
    operation: WebApiOperation,
    error: Error = new XrmWebApiError(`Injected failure of ${operation}.`, INJECTED_FAILURE),
  ): void {
    this.failures.set(operation, [...(this.failures.get(operation) ?? []), error]);
  }

  public createRecord(
    entityName: string,
    record: StoredRecord,
  ): XrmFakePromise<Xrm.CreateResponse> {
    return this.run({ operation: "createRecord", entityName, data: record }, () => {
      const given = record[primaryKeyOf(entityName)];
      if (typeof given === "string" && this.table(entityName).has(normalizeId(given))) {
        throw new XrmWebApiError(
          `A ${entityName} record with id ${given} already exists.`,
          DUPLICATE_RECORD,
        );
      }
      return { entityType: entityName, id: this.addRecord(entityName, record) };
    });
  }

  public retrieveRecord<T = StoredRecord>(
    entityName: string,
    id: string,
    options?: string,
  ): XrmFakePromise<T> {
    return this.run(
      {
        operation: "retrieveRecord",
        entityName,
        id,
        ...(options === undefined ? {} : { options }),
      },
      () => {
        const query = parseQuery(options);
        return project(this.existing(entityName, id), query.select, primaryKeyOf(entityName)) as T;
      },
    );
  }

  public retrieveMultipleRecords<T = StoredRecord>(
    entityName: string,
    options?: string,
    maxPageSize?: number,
  ): XrmFakePromise<Xrm.RetrieveMultipleResult<T>> {
    return this.run(
      {
        operation: "retrieveMultipleRecords",
        entityName,
        ...(options === undefined ? {} : { options }),
      },
      () => {
        const query = parseQuery(options);
        const matching = [...this.table(entityName).values()]
          .filter((record) => matchesFilter(record, query.filter))
          .slice(0, query.top);
        if (matching.length > (maxPageSize ?? Infinity)) {
          unsupported(
            `Paging (${String(matching.length)} results, page size ${String(maxPageSize)}) in retrieveMultipleRecords`,
          );
        }
        const entities = matching.map(
          (record) => project(record, query.select, primaryKeyOf(entityName)) as T,
        );
        return { entities } as Xrm.RetrieveMultipleResult<T>;
      },
    );
  }

  public updateRecord(
    entityName: string,
    id: string,
    data: StoredRecord,
  ): XrmFakePromise<Xrm.UpdateResponse> {
    return this.run({ operation: "updateRecord", entityName, id, data }, () => {
      const record = this.existing(entityName, id);
      Object.assign(record, structuredClone(data));
      return { entityType: entityName, id: normalizeId(id) };
    });
  }

  public deleteRecord(entityName: string, id: string): XrmFakePromise<string> {
    return this.run({ operation: "deleteRecord", entityName, id }, () => {
      this.existing(entityName, id);
      this.table(entityName).delete(normalizeId(id));
      return normalizeId(id);
    });
  }

  public execute(): XrmFakePromise<Xrm.ExecuteResponse> {
    return this.run({ operation: "execute" }, () => unsupported("Xrm.WebApi.online.execute"));
  }

  public executeMultiple(): XrmFakePromise<Xrm.ExecuteResponse[]> {
    return this.run({ operation: "executeMultiple" }, () =>
      unsupported("Xrm.WebApi.online.executeMultiple"),
    );
  }

  public isAvailableOffline(): boolean {
    return false;
  }

  private run<T>(call: WebApiCall, perform: () => T): XrmFakePromise<T> {
    this.log.push(call);
    const failure = this.failures.get(call.operation)?.shift();
    if (failure !== undefined) {
      return XrmFakePromise.reject(failure);
    }
    return XrmFakePromise.from(Promise.resolve().then(perform));
  }

  private table(entityName: string): Map<string, StoredRecord> {
    let table = this.tables.get(entityName);
    if (table === undefined) {
      table = new Map();
      this.tables.set(entityName, table);
    }
    return table;
  }

  private existing(entityName: string, id: string): StoredRecord {
    const record = this.table(entityName).get(normalizeId(id));
    if (record === undefined) {
      throw new XrmWebApiError(`${entityName} with id ${id} does not exist.`, RECORD_NOT_FOUND);
    }
    return record;
  }
}

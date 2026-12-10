// SPDX-License-Identifier: MIT
import type { RawRecord } from "./result.ts";

/** Anything awaitable. Both `Promise` and the `PromiseLike` of the Xrm typings qualify. */
export interface Thenable<T> {
  then(onfulfilled: (value: T) => unknown, onrejected?: (reason: unknown) => unknown): unknown;
}

/** One page of a `retrieveMultipleRecords` answer. */
export interface TransportPage {
  readonly entities: readonly RawRecord[];
  /** Absolute URL of the next page, when there is one. */
  readonly nextLink?: string | undefined;
}

/**
 * What the client needs from the platform. `Xrm.WebApi` and the PCF `context.webAPI` both satisfy it, so
 * either can be passed in directly. Tables are addressed by logical name; `options` is the query string
 * with its leading `?`. `prefer` is an optional `Prefer` header value; transports that cannot set headers
 * may ignore it (the Xrm client API already includes display texts, which the client drops unless asked).
 */
export interface IWebApiTransport {
  createRecord(logicalName: string, data: RawRecord): Thenable<{ readonly id: string }>;
  retrieveRecord(
    logicalName: string,
    id: string,
    options?: string,
    prefer?: string,
  ): Thenable<RawRecord>;
  retrieveMultipleRecords(
    logicalName: string,
    options?: string,
    maxPageSize?: number,
    prefer?: string,
  ): Thenable<TransportPage>;
  updateRecord(logicalName: string, id: string, data: RawRecord): Thenable<unknown>;
  deleteRecord(logicalName: string, id: string): Thenable<unknown>;
}

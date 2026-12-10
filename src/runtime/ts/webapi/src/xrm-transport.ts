// SPDX-License-Identifier: MIT
import type { RawRecord } from "./result.ts";
import type { IWebApiTransport, Thenable, TransportPage } from "./transport.ts";

/** Minimal shape of the platform object this module reads. It is only touched when a call is made. */
interface XrmLike {
  readonly WebApi?: Xrm.WebApi;
}

/** Error text of a missing platform API; the client maps any transport failure to its own key. */
const MISSING = "Xrm.WebApi is not available.";

function platformWebApi(): Xrm.WebApi {
  const webApi = (globalThis as { Xrm?: XrmLike }).Xrm?.WebApi;
  if (webApi === undefined) {
    throw new Error(MISSING);
  }
  return webApi;
}

/**
 * Transport over the global `Xrm.WebApi`, looked up on every call and never at import time. It lets
 * form scripts use the client without registering a transport. PCF controls register
 * `context.webAPI` as `WebApiTokens.Transport` instead.
 */
export function createXrmTransport(): IWebApiTransport {
  return {
    createRecord: (name, data): Thenable<{ readonly id: string }> =>
      platformWebApi().createRecord(name, data),
    retrieveRecord: (name, id, options): Thenable<RawRecord> =>
      platformWebApi().retrieveRecord(name, id, options),
    retrieveMultipleRecords: (name, options, maxPageSize): Thenable<TransportPage> =>
      platformWebApi().retrieveMultipleRecords(name, options, maxPageSize),
    updateRecord: (name, id, data): Thenable<unknown> =>
      platformWebApi().updateRecord(name, id, data),
    deleteRecord: (name, id): Thenable<unknown> => platformWebApi().deleteRecord(name, id),
  };
}

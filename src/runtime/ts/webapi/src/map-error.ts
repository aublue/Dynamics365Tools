// SPDX-License-Identifier: MIT
import { D365Error } from "@d365tools/errors";
import type { TranslationKey } from "@d365tools/i18n";
import {
  webapi_accessDenied,
  webapi_duplicate,
  webapi_invalidRequest,
  webapi_notFound,
  webapi_serverError,
  webapi_throttled,
  webapi_unexpected,
} from "./messages.ts";

type Mapping = readonly [TranslationKey, boolean];

const NOT_FOUND: Mapping = [webapi_notFound.key, true];
const DUPLICATE: Mapping = [webapi_duplicate.key, true];
const ACCESS_DENIED: Mapping = [webapi_accessDenied.key, true];
const THROTTLED: Mapping = [webapi_throttled.key, false];
const INVALID: Mapping = [webapi_invalidRequest.key, true];
const SERVER: Mapping = [webapi_serverError.key, false];
const UNEXPECTED: Mapping = [webapi_unexpected.key, false];

/** Dataverse error codes (HRESULTs as signed numbers). */
const BY_CODE: ReadonlyMap<number, Mapping> = new Map([
  [-2147220969, NOT_FOUND], // 0x80040217 object does not exist
  [-2147220937, DUPLICATE], // 0x80040237 duplicate record
  [-2147220960, ACCESS_DENIED], // 0x80040220 privilege denied
  [-2147220989, INVALID], // 0x80040203 invalid argument
  [-2147015902, THROTTLED], // 0x80072322 request count limit
  [-2147015903, THROTTLED], // 0x80072321 execution time limit
  [-2147015898, THROTTLED], // 0x80072326 concurrency limit
]);

const BY_STATUS: ReadonlyMap<number, Mapping> = new Map([
  [400, INVALID],
  [401, ACCESS_DENIED],
  [403, ACCESS_DENIED],
  [404, NOT_FOUND],
  [409, DUPLICATE],
  [429, THROTTLED],
]);

/** The technical details of a foreign error; for logs only. */
export interface ErrorDetails {
  readonly errorCode?: number;
  readonly status?: number;
  readonly detail?: string;
}

function numberOf(source: object, name: string): number | undefined {
  const value = (source as Readonly<Record<string, unknown>>)[name];
  return typeof value === "number" ? value : undefined;
}

/** Reads error code, HTTP status and the raw message from whatever the platform rejected with. */
export function detailsOf(error: unknown): ErrorDetails {
  if (typeof error !== "object" || error === null) {
    return { detail: String(error) };
  }
  const errorCode = numberOf(error, "errorCode");
  const status = numberOf(error, "status") ?? numberOf(error, "statusCode");
  const message = (error as { readonly message?: unknown }).message;
  return {
    ...(errorCode === undefined ? {} : { errorCode }),
    ...(status === undefined ? {} : { status }),
    ...(typeof message === "string" ? { detail: message } : {}),
  };
}

function mappingOf(details: ErrorDetails): Mapping {
  const byCode = BY_CODE.get(details.errorCode ?? Number.NaN);
  const byStatus = BY_STATUS.get(details.status ?? Number.NaN);
  const found = byCode ?? byStatus;
  if (found !== undefined) {
    return found;
  }
  return (details.status ?? 0) >= 500 ? SERVER : UNEXPECTED;
}

/** Maps a platform failure to a keyed error. The raw message is not part of it. */
export function mapError(details: ErrorDetails, table: string): D365Error {
  const [key, hasTable] = mappingOf(details);
  return new D365Error(key, hasTable ? { table } : {});
}

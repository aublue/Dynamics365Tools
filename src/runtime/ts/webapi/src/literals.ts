// SPDX-License-Identifier: MIT
import type { FieldKind } from "./descriptor.ts";
import { invalidArgument } from "./invalid.ts";

const GUID = /^\{?([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\}?$/i;
const DATE_ONLY = /^\d{4}-\d{2}-\d{2}$/;
const LONE_SURROGATE = /\p{Cs}/u;

/** A value that can appear in a filter. */
export type FilterValue = string | number | boolean | Date | null;

/** Normalizes a GUID (braces and case are accepted) to the lower-case form without braces. */
export function normalizeGuid(value: unknown): string {
  const match = typeof value === "string" ? GUID.exec(value) : null;
  if (match?.[1] === undefined) {
    throw invalidArgument("id");
  }
  return match[1].toLowerCase();
}

/**
 * Quotes a string for an OData URL: single quotes are doubled, then everything that has a meaning in a
 * URL (and all non-ASCII characters) is percent-encoded, so the value cannot leave its literal.
 */
export function quote(value: string): string {
  if (LONE_SURROGATE.test(value)) {
    throw invalidArgument("value");
  }
  return `'${encodeURIComponent(value.replaceAll("'", "''"))}'`;
}

function stringLiteral(value: unknown): string {
  if (typeof value !== "string") {
    throw invalidArgument("value");
  }
  return quote(value);
}

function numberLiteral(value: unknown): string {
  if (!Number.isFinite(value)) {
    throw invalidArgument("value");
  }
  return String(value);
}

function booleanLiteral(value: unknown): string {
  if (typeof value !== "boolean") {
    throw invalidArgument("value");
  }
  return String(value);
}

function dateLiteral(value: unknown): string {
  if (typeof value === "string" && DATE_ONLY.test(value)) {
    return value;
  }
  const date = typeof value === "string" ? new Date(value) : value;
  if (!(date instanceof Date) || Number.isNaN(date.getTime())) {
    throw invalidArgument("value");
  }
  return date.toISOString();
}

const FORMATTERS: Readonly<Record<FieldKind, (value: unknown) => string>> = {
  string: stringLiteral,
  number: numberLiteral,
  boolean: booleanLiteral,
  date: dateLiteral,
  guid: normalizeGuid,
  lookup: normalizeGuid,
};

/** Formats a value as an OData literal for a column of the given kind. `null` is always `null`. */
export function literal(kind: FieldKind, value: unknown): string {
  return value === null ? "null" : FORMATTERS[kind](value);
}

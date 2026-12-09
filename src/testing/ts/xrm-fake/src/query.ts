// SPDX-License-Identifier: MIT
import { XrmFakeError } from "./errors.ts";
import { normalizeId } from "./values.ts";

/** Supported subset of OData query options. */
export interface ParsedQuery {
  readonly select?: readonly string[];
  readonly filter?: readonly Condition[];
  readonly top?: number;
}

type Literal = string | number | boolean | null;

/** A single `field eq literal` comparison. */
export interface Condition {
  readonly field: string;
  readonly value: Literal;
  readonly isGuid: boolean;
}

const SUPPORTED =
  "Supported: $select, $filter with 'field eq literal' conditions joined by 'and', $top.";
const CONDITION = /^\s*([A-Za-z_]\w*)\s+eq\s+('(?:[^']|'')*'|[^\s()']+)\s*/;
const AND = /^and\s+/i;
const GUID = /^\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?$/i;
const NUMBER = /^-?\d+(\.\d+)?$/;
const KEYWORDS: Readonly<Record<string, Literal>> = { null: null, true: true, false: false };

function unsupportedQuery(detail: string): XrmFakeError {
  return new XrmFakeError(`The fake Web API does not support ${detail}. ${SUPPORTED}`);
}

function parseLiteral(token: string): Pick<Condition, "value" | "isGuid"> {
  // Stryker disable next-line MethodExpression: CONDITION only yields tokens that both start and end with a quote or contain none, so startsWith and endsWith are interchangeable.
  if (token.startsWith("'")) {
    return { value: token.slice(1, -1).replaceAll("''", "'"), isGuid: false };
  }
  if (Object.hasOwn(KEYWORDS, token)) {
    return { value: KEYWORDS[token] ?? null, isGuid: false };
  }
  if (GUID.test(token)) {
    return { value: normalizeId(token), isGuid: true };
  }
  if (NUMBER.test(token)) {
    return { value: Number(token), isGuid: false };
  }
  throw unsupportedQuery(`the literal '${token}'`);
}

function parseFilter(text: string): Condition[] {
  const conditions: Condition[] = [];
  let rest = text;
  for (;;) {
    const match = CONDITION.exec(rest);
    if (match === null) {
      throw unsupportedQuery(`the filter '${text}'`);
    }
    const [, field, literal] = match as unknown as [string, string, string];
    conditions.push({ field, ...parseLiteral(literal) });
    rest = rest.slice(match[0].length);
    if (rest === "") {
      return conditions;
    }
    const and = AND.exec(rest);
    if (and === null) {
      throw unsupportedQuery(`the filter '${text}'`);
    }
    rest = rest.slice(and[0].length);
  }
}

function parseTop(text: string): number {
  if (!/^\d+$/.test(text)) {
    throw unsupportedQuery(`$top=${text}`);
  }
  return Number(text);
}

const OPTION_PARSERS: Readonly<Record<string, (value: string) => Partial<ParsedQuery>>> = {
  $select: (value) => ({ select: value.split(",").map((field) => field.trim()) }),
  $filter: (value) => ({ filter: parseFilter(value) }),
  $top: (value) => ({ top: parseTop(value) }),
};

/** Parses `?$select=...&$filter=...&$top=...`; any other option throws an {@link XrmFakeError}. */
export function parseQuery(options: string | undefined): ParsedQuery {
  const text = (options ?? "").replace(/^\?/, "");
  let query: ParsedQuery = {};
  for (const part of text === "" ? [] : text.split("&")) {
    const separator = part.indexOf("=");
    const key = separator < 0 ? part : part.slice(0, separator);
    const parser = Object.hasOwn(OPTION_PARSERS, key) ? OPTION_PARSERS[key] : undefined;
    if (parser === undefined) {
      throw unsupportedQuery(`the query option '${key}'`);
    }
    query = { ...query, ...parser(decodeURIComponent(part.slice(separator + 1))) };
  }
  return query;
}

function matches(condition: Condition, actual: unknown): boolean {
  const { value, isGuid } = condition;
  if (value === null) {
    return actual === null || actual === undefined;
  }
  if (isGuid && typeof actual === "string") {
    return normalizeId(actual) === value;
  }
  if (typeof value === "string" && typeof actual === "string") {
    // Dataverse compares text case-insensitively by default.
    return value.toLowerCase() === actual.toLowerCase();
  }
  return actual === value;
}

/** True when the record satisfies every condition. */
export function matchesFilter(
  record: Readonly<Record<string, unknown>>,
  filter: readonly Condition[] | undefined,
): boolean {
  return (
    filter === undefined || filter.every((condition) => matches(condition, record[condition.field]))
  );
}

/** Copies the selected columns plus the primary key; all columns when nothing is selected. */
export function project(
  record: Readonly<Record<string, unknown>>,
  select: readonly string[] | undefined,
  primaryKey: string,
): Record<string, unknown> {
  if (select === undefined) {
    return structuredClone(record);
  }
  const fields = [primaryKey, ...select].filter((field) => field in record);
  return structuredClone(Object.fromEntries(fields.map((field) => [field, record[field]])));
}

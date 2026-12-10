// SPDX-License-Identifier: MIT
import type { FieldName, TableDescriptor } from "./descriptor.ts";
import { fieldOf, serverName } from "./descriptor.ts";
import type { FilterExpression } from "./filter.ts";
import { invalidArgument } from "./invalid.ts";

const IDENTIFIER = /^[A-Za-z_][A-Za-z0-9_]*$/;

/** Sort criterion. */
export interface OrderBy<Row extends object> {
  readonly field: FieldName<Row>;
  readonly descending?: boolean;
}

/** `$expand` of one navigation property; `columns` are logical names of the related table. */
export interface Expand {
  readonly navigation: string;
  readonly columns?: readonly string[];
}

/** Options of `retrieveMultiple`. `columns` is required: the client never reads all columns. */
export interface Query<Row extends object, C extends FieldName<Row>> {
  readonly columns: readonly C[];
  readonly filter?: FilterExpression;
  readonly orderBy?: readonly OrderBy<Row>[];
  /** Maximum number of records in total. Cannot be combined with `maxPageSize` by the server. */
  readonly top?: number;
  /** Records per page (`Prefer: odata.maxpagesize`). */
  readonly maxPageSize?: number;
  readonly expand?: readonly Expand[];
  /** Also return the formatted values (display texts) in `$formatted`. */
  readonly formattedValues?: boolean;
}

/** `$select` for the given properties. @throws D365Exception when the list is empty or has unknown names. */
export function selectOf<Row extends object>(
  table: TableDescriptor<Row>,
  columns: readonly FieldName<Row>[],
): string {
  if (columns.length === 0) {
    throw invalidArgument("columns");
  }
  return columns.map((name) => serverName(fieldOf(table, name))).join(",");
}

function orderByOf<Row extends object>(
  table: TableDescriptor<Row>,
  orderBy: readonly OrderBy<Row>[],
): string {
  return orderBy
    .map((o) => `${serverName(fieldOf(table, o.field))}${o.descending === true ? " desc" : ""}`)
    .join(",");
}

function expandOf(expand: readonly Expand[]): string {
  return expand
    .map((e) => {
      const names = [e.navigation, ...(e.columns ?? [])];
      if (!names.every((name) => IDENTIFIER.test(name))) {
        throw invalidArgument("expand");
      }
      const select = e.columns === undefined ? "" : `($select=${e.columns.join(",")})`;
      return `${e.navigation}${select}`;
    })
    .join(",");
}

function topOf(top: number): string {
  if (!Number.isInteger(top) || top < 1) {
    throw invalidArgument("top");
  }
  return String(top);
}

/** Builds the query string (with leading `?`) for `retrieveMultiple`. */
export function buildQuery<Row extends object, C extends FieldName<Row>>(
  table: TableDescriptor<Row>,
  query: Query<Row, C>,
): string {
  const parts = [`$select=${selectOf(table, query.columns)}`];
  if (query.filter !== undefined) {
    parts.push(`$filter=${query.filter.text}`);
  }
  if (query.orderBy !== undefined && query.orderBy.length > 0) {
    parts.push(`$orderby=${orderByOf(table, query.orderBy)}`);
  }
  if (query.top !== undefined) {
    parts.push(`$top=${topOf(query.top)}`);
  }
  if (query.expand !== undefined && query.expand.length > 0) {
    parts.push(`$expand=${expandOf(query.expand)}`);
  }
  return `?${parts.join("&")}`;
}

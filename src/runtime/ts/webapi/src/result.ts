// SPDX-License-Identifier: MIT
import type { FieldName, TableDescriptor } from "./descriptor.ts";
import { fieldOf, serverName } from "./descriptor.ts";
import type { Expand } from "./query.ts";

/** Prefer value that makes Dataverse return display texts. */
export const FORMATTED_VALUES_PREFER =
  'odata.include-annotations="OData.Community.Display.V1.FormattedValue"';

const FORMATTED_SUFFIX = "@OData.Community.Display.V1.FormattedValue";

/** A raw server record. */
export type RawRecord = Readonly<Record<string, unknown>>;

/** A record with the requested properties plus the opt-in extras. */
export type TableRecord<Row extends object, C extends FieldName<Row>> = Pick<Row, C> & {
  /** Display texts by property. Empty unless `formattedValues` was requested. */
  readonly $formatted: Readonly<Partial<Record<C, string>>>;
  /** Raw values of the expanded navigation properties by name. */
  readonly $expanded: Readonly<Record<string, unknown>>;
};

function formattedOf<Row extends object, C extends FieldName<Row>>(
  table: TableDescriptor<Row>,
  columns: readonly C[],
  raw: RawRecord,
): Partial<Record<C, string>> {
  const formatted: Partial<Record<C, string>> = {};
  for (const name of columns) {
    const text = raw[`${serverName(fieldOf(table, name))}${FORMATTED_SUFFIX}`];
    if (typeof text === "string") {
      formatted[name] = text;
    }
  }
  return formatted;
}

/** Maps a raw record to the requested properties; missing values become `null`. */
export function toRecord<Row extends object, C extends FieldName<Row>>(
  table: TableDescriptor<Row>,
  columns: readonly C[],
  raw: RawRecord,
  options: { readonly formattedValues: boolean; readonly expand: readonly Expand[] },
): TableRecord<Row, C> {
  const values = Object.fromEntries(
    columns.map((name) => [name, raw[serverName(fieldOf(table, name))] ?? null]),
  );
  const expanded = Object.fromEntries(
    options.expand.map((e) => [e.navigation, raw[e.navigation] ?? null]),
  );
  return {
    ...values,
    $formatted: options.formattedValues ? formattedOf(table, columns, raw) : {},
    $expanded: expanded,
  } as TableRecord<Row, C>;
}

// SPDX-License-Identifier: MIT
import type { LookupValue } from "./types.ts";

/**
 * Kind of a column in the record snapshot. It fixes the type of the value the rules see and tells
 * the form adapter how to read the column.
 */
export type ColumnKind =
  "string" | "number" | "boolean" | "choice" | "choices" | "lookup" | "dateTime";

/** The snapshot value type of a column kind. */
export type ValueOfKind<K extends ColumnKind> = K extends "string" | "dateTime"
  ? string
  : K extends "number" | "choice"
    ? number
    : K extends "boolean"
      ? boolean
      : K extends "lookup"
        ? LookupValue
        : readonly number[];

/** Column logical names with their kinds. */
export type ColumnKinds = Readonly<Record<string, ColumnKind>>;

/**
 * Describes a table for validation: its logical name and the columns the rules read. The generator
 * emits one descriptor per table; until then a project declares it next to its rules.
 */
export interface TableDescriptor<TColumns extends ColumnKinds = ColumnKinds> {
  readonly logicalName: string;
  readonly columns: TColumns;
}

/** The typed record snapshot of a table: every described column, each optional and nullable. */
export type RecordOf<TColumns extends ColumnKinds> = {
  readonly [K in keyof TColumns]?: ValueOfKind<TColumns[K]> | null;
};

/** Column names of a record whose values have the type `TValue`. */
export type ColumnsOfType<TRecord, TValue> = {
  [K in keyof TRecord]-?: NonNullable<TRecord[K]> extends TValue ? K : never;
}[keyof TRecord] &
  string;

/** Declares a table descriptor. Pass the generated `Fields` constants as keys of `columns`. */
export function defineTable<const TColumns extends ColumnKinds>(
  logicalName: string,
  columns: TColumns,
): TableDescriptor<TColumns> {
  return { logicalName, columns };
}

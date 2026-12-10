// SPDX-License-Identifier: MIT
import { invalidArgument } from "./invalid.ts";

/** How the value of a column is written in OData literals. */
export type FieldKind = "string" | "number" | "boolean" | "date" | "guid" | "lookup";

/** Describes one column of a table. */
export interface FieldDescriptor {
  /** Logical (schema) name of the column. */
  readonly column: string;
  readonly kind: FieldKind;
  /**
   * Lookups only: name of the single-valued navigation property used in `<name>@odata.bind`.
   * Defaults to the column name; custom lookups need their schema name here.
   */
  readonly navigation?: string;
}

/**
 * Describes a table for the client. A generator emits one descriptor per table; `Row` is the generated
 * row type whose property names are the keys of `fields`. Lookup properties hold the id of the target.
 */
export interface TableDescriptor<Row extends object> {
  readonly logicalName: string;
  /** Plural name used in URLs and bindings, for example `accounts`. */
  readonly entitySetName: string;
  readonly fields: Readonly<Record<keyof Row & string, FieldDescriptor>>;
}

/** Property names of a row type. */
export type FieldName<Row extends object> = keyof Row & string;

/** The descriptor of a property. @throws D365Exception (`webapi.invalidArgument`) for an unknown property. */
export function fieldOf<Row extends object>(
  table: TableDescriptor<Row>,
  name: FieldName<Row>,
): FieldDescriptor {
  if (!Object.hasOwn(table.fields, name)) {
    throw invalidArgument("field");
  }
  return table.fields[name];
}

/** The name under which the server returns the column: lookups come as `_<column>_value`. */
export function serverName(field: FieldDescriptor): string {
  return field.kind === "lookup" ? `_${field.column}_value` : field.column;
}

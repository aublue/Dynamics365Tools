// SPDX-License-Identifier: MIT
import type { ColumnKind, TableDescriptor } from "../core/table.ts";
import type { RecordSnapshot, SnapshotValue } from "../core/types.ts";

type Converter = (value: unknown) => SnapshotValue;

const asIs: Converter = (value) => value as SnapshotValue;

/** Lookup ids as the server sends them: lower case, without braces. */
export function normalizeId(id: string): string {
  return id.replace(/[{}]/g, "").toLowerCase();
}

function lookup(value: unknown): SnapshotValue {
  const first = (value as readonly Xrm.LookupValue[] | null)?.[0];
  return first === undefined ? null : { id: normalizeId(first.id), logicalName: first.entityType };
}

function dateTime(value: unknown): SnapshotValue {
  return value instanceof Date ? value.toISOString() : null;
}

const CONVERTERS: Readonly<Record<ColumnKind, Converter>> = {
  string: asIs,
  number: asIs,
  boolean: asIs,
  choice: asIs,
  choices: asIs,
  lookup,
  dateTime,
};

/**
 * Reads the record snapshot of a table from the form: every described column that is on the form,
 * converted to the snapshot types (first lookup value, ISO date text). Columns that are not on the
 * form are absent from the snapshot.
 */
export function readSnapshot(formContext: Xrm.FormContext, table: TableDescriptor): RecordSnapshot {
  const record: Record<string, SnapshotValue> = {};
  for (const [name, kind] of Object.entries(table.columns)) {
    const attribute = formContext.getAttribute(name);
    if (attribute !== null) {
      record[name] = CONVERTERS[kind](attribute.getValue());
    }
  }
  return record;
}

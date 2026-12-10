// SPDX-License-Identifier: MIT
import type { FieldDescriptor, FieldName, TableDescriptor } from "./descriptor.ts";
import { fieldOf } from "./descriptor.ts";
import { invalidArgument } from "./invalid.ts";
import { normalizeGuid } from "./literals.ts";

/** Binds a lookup to a record of the target table; create it with {@link bindLookup}. */
export class LookupBinding {
  /** `/<entitySet>(<id>)`, the value of `<navigation>@odata.bind`. */
  constructor(readonly path: string) {}
}

/** Binds a lookup to the record `id` of `target`. */
export function bindLookup<Target extends object>(
  target: TableDescriptor<Target>,
  id: string,
): LookupBinding {
  return new LookupBinding(`/${target.entitySetName}(${normalizeGuid(id)})`);
}

/** Values for `create` and `update`. Lookups take a {@link LookupBinding} (or null to clear). */
export type WriteValues<Row extends object> = {
  readonly [K in FieldName<Row>]?: Row[K] | LookupBinding;
};

function writeLookup(field: FieldDescriptor, value: unknown): [string, unknown] {
  if (value !== null && !(value instanceof LookupBinding)) {
    throw invalidArgument("lookup");
  }
  return [`${field.navigation ?? field.column}@odata.bind`, value === null ? null : value.path];
}

function writeValue(value: unknown): unknown {
  return value instanceof Date ? value.toISOString() : value;
}

/** Turns property values into the request body (column names, `@odata.bind` for lookups). */
export function toBody<Row extends object>(
  table: TableDescriptor<Row>,
  values: WriteValues<Row>,
): Record<string, unknown> {
  const entries = Object.entries(values) as [FieldName<Row>, unknown][];
  if (entries.length === 0) {
    throw invalidArgument("values");
  }
  return Object.fromEntries(
    entries.map(([name, value]) => {
      const field = fieldOf(table, name);
      return field.kind === "lookup"
        ? writeLookup(field, value)
        : [field.column, writeValue(value)];
    }),
  );
}

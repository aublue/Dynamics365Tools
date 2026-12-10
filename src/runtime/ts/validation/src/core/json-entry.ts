// SPDX-License-Identifier: MIT
import type { Validator } from "./validator.ts";
import type { RecordSnapshot, ValidationFailure } from "./types.ts";

/** Version of the JSON contract between the rules bundle and its hosts. */
export const JSON_CONTRACT_VERSION = 1;

/** The JSON a host receives from {@link JsonEntry.validate}. */
export interface JsonValidationResult {
  readonly version: typeof JSON_CONTRACT_VERSION;
  readonly table: string;
  readonly known: boolean;
  readonly failures: readonly ValidationFailure[];
}

/**
 * The global API of a rules bundle. Hosts without a module loader (Jint in plug-ins) call
 * `d365Validation.validate(table, recordJson)` and receive a JSON string.
 */
export interface JsonEntry {
  readonly validate: (table: string, recordJson: string) => string;
}

function parseRecord(recordJson: string): RecordSnapshot {
  const record: unknown = JSON.parse(recordJson);
  if (typeof record !== "object" || record === null || Array.isArray(record)) {
    throw new TypeError("validation.record.notObject");
  }
  return record as RecordSnapshot;
}

/**
 * Wraps a validator in the JSON-in, JSON-out API of the rules bundle. Export the result's members
 * from the bundle entry: `export const { validate } = createJsonEntry(createValidator([...]));`.
 */
export function createJsonEntry(validator: Validator): JsonEntry {
  return {
    validate: (table, recordJson) => {
      const { known, failures } = validator.validate(table, parseRecord(recordJson));
      const result: JsonValidationResult = {
        version: JSON_CONTRACT_VERSION,
        table,
        known,
        failures,
      };
      return JSON.stringify(result);
    },
  };
}

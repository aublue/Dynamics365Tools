// SPDX-License-Identifier: MIT
import { all } from "./rules.ts";
import type { ColumnKinds, RecordOf, TableDescriptor } from "./table.ts";
import type { RecordSnapshot, Rule, ValidationFailure } from "./types.ts";

/** The rules of one table. Create it with {@link ruleSet}. */
export interface RuleSet<TColumns extends ColumnKinds = ColumnKinds> {
  readonly table: TableDescriptor<TColumns>;
  /** Runs every rule of the table in declaration order. */
  readonly validate: (record: RecordSnapshot) => readonly ValidationFailure[];
}

/** Result of validating a record. */
export interface ValidationResult {
  /** False when no rule set exists for the table; `failures` is empty then. */
  readonly known: boolean;
  readonly failures: readonly ValidationFailure[];
}

/** Validates records of the tables it has rule sets for. */
export interface Validator {
  /** Logical names of the tables with rules, in the order given. */
  readonly tables: readonly string[];
  validate(table: string, record: RecordSnapshot): ValidationResult;
}

/** Declares the rules of a table. They run in the given order. */
export function ruleSet<const TColumns extends ColumnKinds>(
  table: TableDescriptor<TColumns>,
  rules: readonly Rule<RecordOf<TColumns>>[],
): RuleSet<TColumns> {
  const combined = all(...rules);
  return { table, validate: (record) => combined(record as RecordOf<TColumns>) };
}

/**
 * Creates a validator over rule sets.
 * @throws RangeError when two rule sets are for the same table.
 */
export function createValidator(ruleSets: readonly RuleSet[]): Validator {
  const byTable = new Map<string, RuleSet>();
  for (const set of ruleSets) {
    if (byTable.has(set.table.logicalName)) {
      throw new RangeError("validation.ruleSet.duplicate");
    }
    byTable.set(set.table.logicalName, set);
  }
  return {
    tables: [...byTable.keys()],
    validate: (table, record) => {
      const set = byTable.get(table);
      return set === undefined
        ? { known: false, failures: [] }
        : { known: true, failures: set.validate(record) };
    },
  };
}

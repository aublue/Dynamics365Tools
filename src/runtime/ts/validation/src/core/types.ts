// SPDX-License-Identifier: MIT

/** A reference to a row, as a lookup column holds it in the record snapshot. */
export interface LookupValue {
  /** Id of the referenced row, lower case without braces. */
  readonly id: string;
  /** Logical name of the referenced table. */
  readonly logicalName: string;
}

/**
 * One column value of a record snapshot. Dates are ISO 8601 strings in UTC, money and decimals are
 * numbers, choices are their numeric values and multi-select choices are arrays of them.
 */
export type SnapshotValue = string | number | boolean | LookupValue | readonly number[] | null;

/** A plain record: column logical name to value. A column that is absent is treated like null. */
export type RecordSnapshot = Readonly<Record<string, SnapshotValue | undefined>>;

/** A placeholder value of a failure. Only JSON scalars, so both runtimes format them alike. */
export type FailureArgument = string | number | boolean | null;

/** Placeholder values of a failure by name. */
export type FailureArguments = Readonly<Record<string, FailureArgument>>;

/**
 * One failed rule: the translation key of the message, its placeholder values and the column the
 * failure belongs to, if any. Messages are never produced inside rules.
 */
export interface ValidationFailure {
  readonly key: string;
  readonly args: FailureArguments;
  readonly field?: string;
}

/**
 * A validation rule: a pure, synchronous and deterministic function of the record snapshot. It must
 * not read the clock, random numbers, globals, `Xrm` or the DOM.
 */
export type Rule<TRecord> = (record: TRecord) => readonly ValidationFailure[];

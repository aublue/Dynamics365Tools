// SPDX-License-Identifier: MIT
import { ValidationKeys, keyOf, type MessageKey } from "./keys.ts";
import type { ColumnsOfType } from "./table.ts";
import type { FailureArguments, Rule, ValidationFailure } from "./types.ts";

/** Options shared by the built-in rules. */
export interface RuleOptions {
  /** Key of the message to report instead of the built-in one. */
  readonly message?: MessageKey;
}

/** Bounds of {@link range}; at least one is required. */
export interface RangeBounds {
  readonly min?: number;
  readonly max?: number;
}

/** Definition of a {@link crossField} rule. */
export interface CrossFieldDefinition<TRecord> {
  /** Columns the rule reads; the failure is reported on the first one. */
  readonly fields: readonly [keyof TRecord & string, ...(keyof TRecord & string)[]];
  /** Returns true when the record is valid. */
  readonly test: (record: TRecord) => boolean;
  readonly message: MessageKey;
  /** Placeholder values of the message. */
  readonly args?: (record: TRecord) => FailureArguments;
}

const NONE: readonly ValidationFailure[] = [];

/** Flags a pattern may use: `i` and `m`. Others are stateful (`g`, `y`) or differ in Jint (`u`, `v`, `s`, `d`). */
const ALLOWED_FLAGS = /^[im]*$/;

/** Creates a failure. */
export function failure(key: string, args: FailureArguments, field?: string): ValidationFailure {
  return field === undefined ? { key, args } : { key, args, field };
}

/** Whether a value counts as missing: absent, null, a blank text or an empty list. */
export function isEmpty(value: unknown): boolean {
  if (value === undefined || value === null) {
    return true;
  }
  if (typeof value === "string") {
    return value.trim().length === 0;
  }
  return Array.isArray(value) && value.length === 0;
}

function read(record: unknown, field: string): unknown {
  return (record as Readonly<Record<string, unknown>>)[field];
}

function single(
  holds: boolean,
  options: RuleOptions | undefined,
  fallback: string,
  args: FailureArguments,
  field: string,
): readonly ValidationFailure[] {
  if (holds) {
    return NONE;
  }
  const key = options?.message === undefined ? fallback : keyOf(options.message);
  return [failure(key, args, field)];
}

/** The column must have a value (see {@link isEmpty}). */
export function required<TRecord>(
  field: keyof TRecord & string,
  options?: RuleOptions,
): Rule<TRecord> {
  return (record) =>
    single(!isEmpty(read(record, field)), options, ValidationKeys.required, {}, field);
}

/** A text column must not be longer than `max` characters. Empty values pass. */
export function maxLength<TRecord>(
  field: ColumnsOfType<TRecord, string>,
  max: number,
  options?: RuleOptions,
): Rule<TRecord> {
  return (record) => {
    const value = read(record, field);
    const holds = typeof value !== "string" || value.length <= max;
    return single(holds, options, ValidationKeys.maxLength, { max }, field);
  };
}

function rangeMessage(bounds: RangeBounds): { key: string; args: FailureArguments } {
  if (bounds.min !== undefined && bounds.max !== undefined) {
    return { key: ValidationKeys.range, args: { min: bounds.min, max: bounds.max } };
  }
  if (bounds.min !== undefined) {
    return { key: ValidationKeys.min, args: { min: bounds.min } };
  }
  if (bounds.max !== undefined) {
    return { key: ValidationKeys.max, args: { max: bounds.max } };
  }
  throw new RangeError("validation.range.noBounds");
}

/** A number column must lie within the bounds (inclusive). Empty values pass. */
export function range<TRecord>(
  field: ColumnsOfType<TRecord, number>,
  bounds: RangeBounds,
  options?: RuleOptions,
): Rule<TRecord> {
  const { key, args } = rangeMessage(bounds);
  const min = bounds.min ?? -Infinity;
  const max = bounds.max ?? Infinity;
  return (record) => {
    const value = read(record, field);
    const holds = typeof value !== "number" || (value >= min && value <= max);
    return single(holds, options, key, args, field);
  };
}

/**
 * A text column must match the regular expression. Empty values pass. Only the flags `i` and `m`
 * are allowed, because the expression runs in JavaScript and, in plug-ins, through Jint on .NET.
 */
export function pattern<TRecord>(
  field: ColumnsOfType<TRecord, string>,
  expression: RegExp,
  options?: RuleOptions,
): Rule<TRecord> {
  if (!ALLOWED_FLAGS.test(expression.flags)) {
    throw new RangeError("validation.pattern.flags");
  }
  return (record) => {
    const value = read(record, field);
    const holds = typeof value !== "string" || isEmpty(value) || expression.test(value);
    return single(holds, options, ValidationKeys.pattern, {}, field);
  };
}

/** Runs all rules and returns their failures in order. */
export function all<TRecord>(...rules: readonly Rule<TRecord>[]): Rule<TRecord> {
  return (record) => rules.flatMap((rule) => rule(record));
}

/** Runs the rules only when the condition holds for the record. */
export function when<TRecord>(
  condition: (record: TRecord) => boolean,
  ...rules: readonly Rule<TRecord>[]
): Rule<TRecord> {
  const combined = all(...rules);
  return (record) => (condition(record) ? combined(record) : NONE);
}

/** A rule over several columns; the failure is reported on the first of `fields`. */
export function crossField<TRecord>(definition: CrossFieldDefinition<TRecord>): Rule<TRecord> {
  const key = keyOf(definition.message);
  const [field] = definition.fields;
  return (record) =>
    definition.test(record) ? NONE : [failure(key, definition.args?.(record) ?? {}, field)];
}

// SPDX-License-Identifier: MIT

export type AttributeValue = Xrm.Attributes.AttributeValues;

function isLookupValue(value: unknown): value is Xrm.LookupValue {
  const candidate = value as Partial<Xrm.LookupValue> | null | undefined;
  return typeof candidate?.id === "string" && typeof candidate.entityType === "string";
}

const isFiniteNumber = (value: unknown): boolean => Number.isFinite(value);

/** Checks the JavaScript shape of a value for a column type, ignoring option set membership. */
const shapeChecks: Record<Xrm.Attributes.AttributeType, (value: unknown) => boolean> = {
  string: (value) => typeof value === "string",
  memo: (value) => typeof value === "string",
  integer: (value) => Number.isInteger(value),
  decimal: isFiniteNumber,
  double: isFiniteNumber,
  money: isFiniteNumber,
  boolean: (value) => typeof value === "boolean",
  optionset: (value) => Number.isInteger(value),
  multiselectoptionset: (value) => Array.isArray(value) && value.every((v) => Number.isInteger(v)),
  datetime: (value) => value instanceof Date && !Number.isNaN(value.getTime()),
  lookup: (value) => Array.isArray(value) && value.every(isLookupValue),
};

export function hasShapeOf(type: Xrm.Attributes.AttributeType, value: unknown): boolean {
  return shapeChecks[type](value);
}

/** Normalizes a GUID for comparisons: no braces, lower case. */
export function normalizeId(id: string): string {
  return id.replace(/[{}]/g, "").toLowerCase();
}

/** Formats a GUID the way the form API reports record ids: upper case in braces. */
export function formatFormId(id: string): string {
  return `{${normalizeId(id).toUpperCase()}}`;
}

function itemsEqual(a: unknown, b: unknown): boolean {
  if (isLookupValue(a) && isLookupValue(b)) {
    return normalizeId(a.id) === normalizeId(b.id) && a.entityType === b.entityType;
  }
  return a === b;
}

function arraysEqual(a: readonly unknown[], b: readonly unknown[]): boolean {
  return a.length === b.length && a.every((item, index) => itemsEqual(item, b[index]));
}

/** Value equality as used for dirty tracking. */
export function valuesEqual(a: AttributeValue | null, b: AttributeValue | null): boolean {
  if (a instanceof Date && b instanceof Date) {
    return a.getTime() === b.getTime();
  }
  if (Array.isArray(a) && Array.isArray(b)) {
    return arraysEqual(a, b);
  }
  return a === b;
}

/** Copies arrays and dates so callers cannot mutate the stored value. */
export function copyValue<T extends AttributeValue | null>(value: T): T {
  if (value instanceof Date) {
    return new Date(value.getTime()) as T;
  }
  if (Array.isArray(value)) {
    return value.map((item: unknown) =>
      typeof item === "object" && item !== null ? { ...item } : item,
    ) as T;
  }
  return value;
}

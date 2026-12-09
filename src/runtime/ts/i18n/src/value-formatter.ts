// SPDX-License-Identifier: MIT

/** A placeholder value. Only these kinds have a text form that is identical to the .NET runtime. */
export type TranslationValue = string | number | bigint | boolean | null | undefined;

/** Placeholder values by name. */
export type TranslationParams = Readonly<Record<string, TranslationValue>>;

/** Formats a number like .NET with the invariant culture: `NaN`, `Infinity`, and `E+21` / `E-07` exponents. */
function formatNumber(value: number): string {
  if (Number.isNaN(value)) {
    return "NaN";
  }
  if (!Number.isFinite(value)) {
    return value > 0 ? "Infinity" : "-Infinity";
  }
  return String(value)
    .replace("e", "E")
    .replace(/E([+-])(\d)$/, (_match, sign: string, digit: string) => `E${sign}0${digit}`);
}

/** Turns a value into text: null and undefined are empty, booleans lower case, numbers invariant. */
export function formatValue(value: TranslationValue): string {
  if (value === null || value === undefined) {
    return "";
  }
  return typeof value === "number" ? formatNumber(value) : String(value);
}

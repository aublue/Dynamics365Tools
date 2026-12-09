// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { copyValue, formatFormId, hasShapeOf, normalizeId, valuesEqual } from "../src/values.ts";

type Value = Parameters<typeof valuesEqual>[0];
const asValue = (value: unknown): Value => value as Value;

describe("hasShapeOf", () => {
  it.each([
    ["string", "a", true],
    ["string", 1, false],
    ["memo", "a", true],
    ["memo", 1, false],
    ["integer", 2, true],
    ["integer", 2.5, false],
    ["decimal", 2.5, true],
    ["decimal", "2.5", false],
    ["decimal", Infinity, false],
    ["money", 2.5, true],
    ["money", NaN, false],
    ["double", 0.1, true],
    ["boolean", false, true],
    ["boolean", 0, false],
    ["optionset", 3, true],
    ["optionset", 3.5, false],
    ["multiselectoptionset", [1, 2], true],
    ["multiselectoptionset", [1, "a"], false],
    ["multiselectoptionset", 1, false],
    ["datetime", new Date(0), true],
    ["datetime", new Date(Number.NaN), false],
    ["datetime", "2026-01-01", false],
    ["lookup", [{ id: "a", entityType: "contact" }], true],
    ["lookup", [{ id: "a" }], false],
    ["lookup", [{ entityType: "contact" }], false],
    ["lookup", [null], false],
    ["lookup", ["a"], false],
    ["lookup", { id: "a", entityType: "contact" }, false],
  ] as const)("%s accepts %j: %s", (type, value, expected) => {
    expect(hasShapeOf(type, value)).toBe(expected);
  });
});

describe("id helpers", () => {
  it("normalizes braces and case", () => {
    expect(normalizeId("{AbC-1}")).toBe("abc-1");
    expect(normalizeId("{a}{b}")).toBe("ab");
  });

  it("formats form ids upper case in braces", () => {
    expect(formatFormId("abc-1")).toBe("{ABC-1}");
    expect(formatFormId("{abc-1}")).toBe("{ABC-1}");
  });
});

describe("valuesEqual", () => {
  const lookup = (id: string, entityType = "contact"): { id: string; entityType: string } => ({
    id,
    entityType,
  });

  it("compares dates by time", () => {
    expect(valuesEqual(new Date(5), new Date(5))).toBe(true);
    expect(valuesEqual(new Date(5), new Date(6))).toBe(false);
    expect(valuesEqual(new Date(5), null)).toBe(false);
    expect(valuesEqual(null, new Date(5))).toBe(false);
  });

  it("compares scalar arrays element by element", () => {
    expect(valuesEqual([1, 2], [1, 2])).toBe(true);
    expect(valuesEqual([1, 2], [1, 3])).toBe(false);
    expect(valuesEqual([1, 2], [1])).toBe(false);
    expect(valuesEqual([1], [1, 2])).toBe(false);
    expect(valuesEqual([], [])).toBe(true);
    expect(valuesEqual([1], null)).toBe(false);
    expect(valuesEqual(null, [1])).toBe(false);
  });

  it("compares lookups by normalized id and entity type", () => {
    expect(valuesEqual([lookup("{AA}")], [lookup("aa")])).toBe(true);
    expect(valuesEqual([lookup("aa")], [lookup("bb")])).toBe(false);
    expect(valuesEqual([lookup("aa")], [lookup("aa", "account")])).toBe(false);
    expect(valuesEqual([lookup("aa"), lookup("bb")], [lookup("aa"), lookup("cc")])).toBe(false);
    expect(valuesEqual([lookup("aa")], [lookup("aa"), lookup("bb")])).toBe(false);
  });

  it("never equates lookups with other values", () => {
    expect(valuesEqual([lookup("aa")], asValue(["aa"]))).toBe(false);
    expect(valuesEqual(asValue(["aa"]), [lookup("aa")])).toBe(false);
    expect(valuesEqual(asValue([null]), asValue([null]))).toBe(true);
    expect(valuesEqual(asValue([null]), [lookup("aa")])).toBe(false);
  });

  it("falls back to strict equality", () => {
    expect(valuesEqual(1, 1)).toBe(true);
    expect(valuesEqual(1, 2)).toBe(false);
    expect(valuesEqual(null, null)).toBe(true);
  });
});

describe("copyValue", () => {
  it("copies dates, arrays and their objects", () => {
    const date = new Date(7);
    const lookups = [{ id: "a", entityType: "contact" }];
    const dateCopy = copyValue(date);
    const lookupCopy = copyValue(lookups);

    expect(dateCopy).not.toBe(date);
    expect(dateCopy.getTime()).toBe(7);
    expect(lookupCopy).toEqual(lookups);
    expect(lookupCopy[0]).not.toBe(lookups[0]);
    expect(copyValue([1, 2])).toEqual([1, 2]);
    expect(copyValue("x")).toBe("x");
    expect(copyValue(null)).toBeNull();
  });
});

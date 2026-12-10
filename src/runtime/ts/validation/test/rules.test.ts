// SPDX-License-Identifier: MIT
import { defineEntry, translationKey } from "@d365tools/i18n";
import { describe, expect, it } from "vitest";
import {
  ValidationKeys,
  all,
  crossField,
  defineTable,
  failure,
  isEmpty,
  maxLength,
  pattern,
  range,
  required,
  when,
  type RecordOf,
} from "../src/index.ts";

const Table = defineTable("acme_thing", {
  name: "string",
  amount: "number",
  tags: "choices",
  active: "boolean",
});
type Thing = RecordOf<typeof Table.columns>;

const custom = translationKey("acme.custom");
const customEntry = defineEntry(translationKey("acme.entry"), { en: "x" });

describe("defineTable", () => {
  it("keeps the logical name and the column kinds", () => {
    expect(Table).toEqual({
      logicalName: "acme_thing",
      columns: { name: "string", amount: "number", tags: "choices", active: "boolean" },
    });
  });
});

describe("failure", () => {
  it("leaves out an absent field", () => {
    expect(failure("a.b", { n: 1 })).toEqual({ key: "a.b", args: { n: 1 } });
    expect(Object.keys(failure("a.b", {}))).toEqual(["key", "args"]);
    expect(failure("a.b", {}, "name")).toEqual({ key: "a.b", args: {}, field: "name" });
  });
});

describe("isEmpty", () => {
  it.each([undefined, null, "", "  ", "\t\n", []])("treats %j as empty", (value) => {
    expect(isEmpty(value)).toBe(true);
  });

  it.each(["a", " a ", 0, false, true, [1], {}])("treats %j as a value", (value) => {
    expect(isEmpty(value)).toBe(false);
  });
});

describe("required", () => {
  const rule = required<Thing>("name");

  it("reports a missing value on the column", () => {
    expect(rule({})).toEqual([{ key: ValidationKeys.required, args: {}, field: "name" }]);
    expect(rule({ name: "  " })).toHaveLength(1);
  });

  it("passes a value", () => {
    expect(rule({ name: "x" })).toEqual([]);
  });

  it("reports a custom key or entry", () => {
    expect(required<Thing>("name", { message: custom })({})).toEqual([
      { key: "acme.custom", args: {}, field: "name" },
    ]);
    expect(required<Thing>("name", { message: customEntry })({})[0]?.key).toBe("acme.entry");
  });
});

describe("maxLength", () => {
  const rule = maxLength<Thing>("name", 3);

  it("passes up to the limit and empty values", () => {
    expect(rule({ name: "abc" })).toEqual([]);
    expect(rule({})).toEqual([]);
    expect(rule({ name: null })).toEqual([]);
  });

  it("reports longer texts with the limit", () => {
    expect(rule({ name: "abcd" })).toEqual([
      { key: ValidationKeys.maxLength, args: { max: 3 }, field: "name" },
    ]);
  });

  it("ignores values of another type", () => {
    expect(rule({ name: 12345 } as unknown as Thing)).toEqual([]);
  });
});

describe("range", () => {
  it("checks both bounds inclusively", () => {
    const rule = range<Thing>("amount", { min: 1, max: 3 });
    const expected = [{ key: ValidationKeys.range, args: { min: 1, max: 3 }, field: "amount" }];

    expect(rule({ amount: 1 })).toEqual([]);
    expect(rule({ amount: 3 })).toEqual([]);
    expect(rule({ amount: 0.99 })).toEqual(expected);
    expect(rule({ amount: 3.01 })).toEqual(expected);
  });

  it("checks a lower bound only", () => {
    const rule = range<Thing>("amount", { min: 0 });

    expect(rule({ amount: 1e300 })).toEqual([]);
    expect(rule({ amount: -1 })).toEqual([
      { key: ValidationKeys.min, args: { min: 0 }, field: "amount" },
    ]);
  });

  it("checks an upper bound only", () => {
    const rule = range<Thing>("amount", { max: 0 });

    expect(rule({ amount: -1e300 })).toEqual([]);
    expect(rule({ amount: 1 })).toEqual([
      { key: ValidationKeys.max, args: { max: 0 }, field: "amount" },
    ]);
  });

  it("passes empty values and values of another type", () => {
    const rule = range<Thing>("amount", { min: 1 });

    expect(rule({})).toEqual([]);
    expect(rule({ amount: null })).toEqual([]);
    expect(rule({ amount: "0" } as unknown as Thing)).toEqual([]);
  });

  it("needs a bound", () => {
    expect(() => range<Thing>("amount", {})).toThrow(new RangeError("validation.range.noBounds"));
  });

  it("reports a custom key", () => {
    expect(range<Thing>("amount", { min: 1 }, { message: custom })({ amount: 0 })).toEqual([
      { key: "acme.custom", args: { min: 1 }, field: "amount" },
    ]);
  });
});

describe("pattern", () => {
  it("reports texts that do not match", () => {
    const rule = pattern<Thing>("name", /^[a-z]+$/);

    expect(rule({ name: "abc" })).toEqual([]);
    expect(rule({ name: "ab1" })).toEqual([
      { key: ValidationKeys.pattern, args: {}, field: "name" },
    ]);
  });

  it("passes empty values and values of another type", () => {
    const rule = pattern<Thing>("name", /^x$/);

    expect(rule({})).toEqual([]);
    expect(rule({ name: " " })).toEqual([]);
    expect(rule({ name: 1 } as unknown as Thing)).toEqual([]);
  });

  it.each(["i", "m", "im", ""])("allows the flags %j", (flags) => {
    expect(() => pattern<Thing>("name", new RegExp("x", flags))).not.toThrow();
  });

  it.each(["g", "y", "u", "s", "d", "gi"])("rejects the flags %j", (flags) => {
    expect(() => pattern<Thing>("name", new RegExp("x", flags))).toThrow(
      new RangeError("validation.pattern.flags"),
    );
  });

  it("reports a custom key", () => {
    expect(pattern<Thing>("name", /^x$/, { message: custom })({ name: "y" })[0]?.key).toBe(
      "acme.custom",
    );
  });
});

describe("all and when", () => {
  const both = all<Thing>(required("name"), required("amount"));

  it("runs every rule in order", () => {
    expect(both({}).map((item) => item.field)).toEqual(["name", "amount"]);
    expect(all<Thing>()({})).toEqual([]);
  });

  it("runs the rules only when the condition holds", () => {
    const rule = when<Thing>(
      (thing) => thing.active === true,
      required("name"),
      required("amount"),
    );

    expect(rule({ active: false })).toEqual([]);
    expect(rule({ active: true }).map((item) => item.field)).toEqual(["name", "amount"]);
  });
});

describe("crossField", () => {
  const rule = crossField<Thing>({
    fields: ["amount", "name"],
    test: (thing) => (thing.amount ?? 0) < 10,
    message: customEntry,
    args: (thing) => ({ amount: thing.amount ?? null }),
  });

  it("reports on the first column with the arguments", () => {
    expect(rule({ amount: 1 })).toEqual([]);
    expect(rule({ amount: 10 })).toEqual([
      { key: "acme.entry", args: { amount: 10 }, field: "amount" },
    ]);
  });

  it("uses empty arguments by default", () => {
    const plain = crossField<Thing>({ fields: ["name"], test: () => false, message: custom });

    expect(plain({})).toEqual([{ key: "acme.custom", args: {}, field: "name" }]);
  });
});

// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import {
  JSON_CONTRACT_VERSION,
  createJsonEntry,
  createValidator,
  defineTable,
  required,
  ruleSet,
  type Validator,
} from "../src/index.ts";

const Account = defineTable("account", { name: "string" });
const Contact = defineTable("contact", { lastname: "string" });
const accountRules = ruleSet(Account, [required("name")]);
const contactRules = ruleSet(Contact, [required("lastname")]);

describe("ruleSet", () => {
  it("keeps the table and runs the rules in order", () => {
    const set = ruleSet(Account, [required("name"), required("name")]);

    expect(set.table).toBe(Account);
    expect(set.validate({})).toHaveLength(2);
    expect(set.validate({ name: "x" })).toEqual([]);
  });
});

describe("createValidator", () => {
  const validator = (): Validator => createValidator([accountRules, contactRules]);

  it("lists its tables in order", () => {
    expect(validator().tables).toEqual(["account", "contact"]);
  });

  it("runs the rule set of the table", () => {
    expect(validator().validate("contact", {})).toEqual({
      known: true,
      failures: [{ key: "validation.required", args: {}, field: "lastname" }],
    });
    expect(validator().validate("account", { name: "x" })).toEqual({ known: true, failures: [] });
  });

  it("reports a table without rules", () => {
    expect(validator().validate("lead", { name: null })).toEqual({ known: false, failures: [] });
  });

  it("rejects two rule sets for one table", () => {
    expect(() => createValidator([accountRules, accountRules])).toThrow(
      new RangeError("validation.ruleSet.duplicate"),
    );
  });
});

describe("createJsonEntry", () => {
  const entry = {
    validate: (table: string, json: string): string =>
      createJsonEntry(createValidator([accountRules])).validate(table, json),
  };

  it("answers with the versioned JSON result", () => {
    expect(JSON_CONTRACT_VERSION).toBe(1);
    expect(entry.validate("account", '{"name":null}')).toBe(
      '{"version":1,"table":"account","known":true,"failures":[{"key":"validation.required","args":{},"field":"name"}]}',
    );
    expect(entry.validate("lead", "{}")).toBe(
      '{"version":1,"table":"lead","known":false,"failures":[]}',
    );
  });

  it.each(["null", "[]", "1", '"x"'])("rejects the record %s", (json) => {
    expect(() => entry.validate("account", json)).toThrow(
      new TypeError("validation.record.notObject"),
    );
  });

  it("rejects invalid JSON", () => {
    expect(() => entry.validate("account", "{")).toThrow(SyntaxError);
  });
});

// SPDX-License-Identifier: MIT
import { beforeEach, describe, expect, it } from "vitest";
import type { Filters } from "../src/index.ts";
import { createFilters } from "../src/index.ts";
import type { Account } from "./fixtures.ts";
import { ID, accountTable, contactTable } from "./fixtures.ts";

let f: Filters<Account>;
beforeEach(() => {
  f = createFilters(accountTable);
});

/** The error key and the name of the offending argument, or undefined when nothing was thrown. */
function rejection(action: () => unknown): string | undefined {
  try {
    action();
  } catch (error) {
    const { key, params } = (error as { error: { key: string; params: { argument?: string } } })
      .error;
    return `${key}:${params.argument ?? ""}`;
  }
  return undefined;
}

describe("comparison", () => {
  it.each([
    ["eq", (x: Filters<Account>) => x.eq("name", "x"), "name eq 'x'"],
    ["ne", (x: Filters<Account>) => x.ne("name", "x"), "name ne 'x'"],
    ["gt", (x: Filters<Account>) => x.gt("revenue", 5), "revenue gt 5"],
    ["lt", (x: Filters<Account>) => x.lt("revenue", 5.5), "revenue lt 5.5"],
    ["ge", (x: Filters<Account>) => x.ge("revenue", -1), "revenue ge -1"],
    ["le", (x: Filters<Account>) => x.le("revenue", 0), "revenue le 0"],
    ["boolean", (x: Filters<Account>) => x.eq("donotemail", false), "donotemail eq false"],
    ["true", (x: Filters<Account>) => x.eq("donotemail", true), "donotemail eq true"],
    ["null", (x: Filters<Account>) => x.eq("name", null), "name eq null"],
  ])("%s", (_name, build, text) => {
    expect(build(f).text).toBe(text);
  });

  it("formats dates as ISO instants or date-only values", () => {
    expect(f.ge("createdon", new Date("2026-01-02T03:04:05.678Z")).text).toBe(
      "createdon ge 2026-01-02T03:04:05.678Z",
    );
    expect(f.ge("createdon", "2026-01-02").text).toBe("createdon ge 2026-01-02");
    expect(f.ge("createdon", "2026-01-02T03:04:05Z").text).toBe(
      "createdon ge 2026-01-02T03:04:05.000Z",
    );
  });

  it("uses the server name of lookups and a normalized guid", () => {
    expect(f.eq("primarycontactid", `{${ID.toUpperCase()}}`).text).toBe(
      `_primarycontactid_value eq ${ID}`,
    );
    expect(f.eq("accountid", ID).text).toBe(`accountid eq ${ID}`);
  });

  it("rejects values that do not match the column kind", () => {
    const looksLikeDate = { toString: () => "2026-01-02" } as unknown as string;
    const bad = [
      () => f.eq("name", 5),
      () => f.eq("revenue", "5"),
      () => f.eq("revenue", Number.NaN),
      () => f.eq("revenue", Infinity),
      () => f.eq("donotemail", "true"),
      () => f.eq("donotemail", 1),
      () => f.eq("createdon", "not a date"),
      () => f.eq("createdon", new Date(Number.NaN)),
      () => f.eq("createdon", 5),
      () => f.eq("createdon", looksLikeDate),
    ];
    for (const action of bad) {
      expect(rejection(action)).toBe("webapi.invalidArgument:value");
    }
  });

  it("names the id as the invalid argument for a bad guid", () => {
    const looksLikeGuid = { toString: () => ID } as unknown as string;
    for (const value of ["1234", `${ID}'; drop`, looksLikeGuid, 7]) {
      expect(rejection(() => f.eq("accountid", value))).toBe("webapi.invalidArgument:id");
      expect(rejection(() => f.eq("primarycontactid", value))).toBe("webapi.invalidArgument:id");
    }
  });

  it("rejects unknown properties", () => {
    expect(rejection(() => f.eq("nope" as keyof Account, "x"))).toBe(
      "webapi.invalidArgument:field",
    );
    expect(rejection(() => f.eq("toString" as keyof Account, "x"))).toBe(
      "webapi.invalidArgument:field",
    );
  });
});

describe("string escaping", () => {
  it("doubles single quotes", () => {
    expect(f.eq("name", "O'Brien").text).toBe("name eq 'O''Brien'");
    expect(f.eq("name", "''").text).toBe("name eq ''''''");
  });

  it("percent-encodes characters that have a meaning in a URL", () => {
    expect(f.eq("name", "a&b#c%d+e f").text).toBe("name eq 'a%26b%23c%25d%2Be%20f'");
    expect(f.eq("name", "x' or name ne '").text).toBe("name eq 'x''%20or%20name%20ne%20'''");
  });

  it("percent-encodes unicode, including surrogate pairs", () => {
    expect(f.eq("name", "Müller").text).toBe("name eq 'M%C3%BCller'");
    expect(f.eq("name", "日本").text).toBe("name eq '%E6%97%A5%E6%9C%AC'");
    expect(f.eq("name", "😀").text).toBe("name eq '%F0%9F%98%80'");
  });

  it("rejects lone surrogates instead of sending a broken URL", () => {
    expect(rejection(() => f.eq("name", "\ud800"))).toBe("webapi.invalidArgument:value");
    expect(rejection(() => f.contains("name", "a\udc00b"))).toBe("webapi.invalidArgument:value");
  });
});

describe("string functions", () => {
  it("builds contains, startswith and endswith", () => {
    expect(f.contains("name", "it's").text).toBe("contains(name,'it''s')");
    expect(f.startswith("name", "A").text).toBe("startswith(name,'A')");
    expect(f.endswith("name", "Ö").text).toBe("endswith(name,'%C3%96')");
  });

  it("rejects non-string values", () => {
    expect(rejection(() => f.contains("name", 5 as unknown as string))).toBe(
      "webapi.invalidArgument:value",
    );
  });
});

describe("null checks and composition", () => {
  it("builds isNull and isNotNull", () => {
    expect(f.isNull("name").text).toBe("name eq null");
    expect(f.isNotNull("primarycontactid").text).toBe("_primarycontactid_value ne null");
  });

  it("combines with and, or and not", () => {
    const a = f.eq("name", "a");
    const b = f.gt("revenue", 1);
    const c = f.isNull("createdon");
    expect(f.and(a, b).text).toBe("(name eq 'a' and revenue gt 1)");
    expect(f.or(a, b, c).text).toBe("(name eq 'a' or revenue gt 1 or createdon eq null)");
    expect(f.and(f.or(a, b), c).text).toBe("((name eq 'a' or revenue gt 1) and createdon eq null)");
    expect(f.not(a).text).toBe("not (name eq 'a')");
  });

  it("returns a single part unchanged and rejects an empty list", () => {
    const a = f.eq("name", "a");
    expect(f.and(a)).toBe(a);
    expect(f.or(a)).toBe(a);
    expect(rejection(() => f.and())).toBe("webapi.invalidArgument:filter");
    expect(rejection(() => f.or())).toBe("webapi.invalidArgument:filter");
  });

  it("works for another table", () => {
    expect(createFilters(contactTable).eq("parentcustomerid", ID).text).toBe(
      `_parentcustomerid_value eq ${ID}`,
    );
  });
});

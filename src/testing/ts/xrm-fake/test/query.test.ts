// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { matchesFilter, parseQuery, project } from "../src/query.ts";

const GUID = "7D2B9F4E-1C3A-4E5F-9A8B-0C1D2E3F4A5B";
const SUPPORTED =
  "Supported: $select, $filter with 'field eq literal' conditions joined by 'and', $top.";

describe("parseQuery", () => {
  it("returns an empty query for nothing", () => {
    expect(parseQuery(undefined)).toEqual({});
    expect(parseQuery("")).toEqual({});
    expect(parseQuery("?")).toEqual({});
  });

  it("parses select with trimmed field names", () => {
    expect(parseQuery("?$select=name, revenue ,city")).toEqual({
      select: ["name", "revenue", "city"],
    });
  });

  it("parses top", () => {
    expect(parseQuery("$top=25")).toEqual({ top: 25 });
    expect(parseQuery("?$top=0")).toEqual({ top: 0 });
  });

  it("only strips a leading question mark", () => {
    expect(parseQuery("$filter=name eq 'a?b'")).toEqual({
      filter: [{ field: "name", value: "a?b", isGuid: false }],
    });
  });

  it("parses typed literals", () => {
    expect(
      parseQuery(
        `?$filter=a eq null and b eq true and c eq false and d eq 5 and e eq -1.5 and f eq ${GUID} and g eq 'it''s'`,
      ).filter,
    ).toEqual([
      { field: "a", value: null, isGuid: false },
      { field: "b", value: true, isGuid: false },
      { field: "c", value: false, isGuid: false },
      { field: "d", value: 5, isGuid: false },
      { field: "e", value: -1.5, isGuid: false },
      { field: "f", value: GUID.toLowerCase(), isGuid: true },
      { field: "g", value: "it's", isGuid: false },
    ]);
  });

  it("normalizes braces around guids and decodes escapes", () => {
    expect(parseQuery(`$filter=id eq {${GUID}}`).filter).toEqual([
      { field: "id", value: GUID.toLowerCase(), isGuid: true },
    ]);
    expect(parseQuery("$filter=name%20eq%20'a%20b'").filter).toEqual([
      { field: "name", value: "a b", isGuid: false },
    ]);
  });

  it("combines options", () => {
    expect(parseQuery("?$select=name&$top=3&$filter=name eq 'x'")).toEqual({
      select: ["name"],
      top: 3,
      filter: [{ field: "name", value: "x", isGuid: false }],
    });
  });

  it.each(["$top=abc", "$top=12abc", "$top=abc12", "$top=", "$top=1.5", "$top=-1"])(
    "rejects %s",
    (options) => {
      const value = options.slice("$top=".length);
      expect(() => parseQuery(options)).toThrow(
        `The fake Web API does not support $top=${value}. ${SUPPORTED}`,
      );
    },
  );

  it("names the unsupported option", () => {
    expect(() => parseQuery("$orderby=name")).toThrow(
      `The fake Web API does not support the query option '$orderby'. ${SUPPORTED}`,
    );
    expect(() => parseQuery("=x")).toThrow(
      `The fake Web API does not support the query option ''. ${SUPPORTED}`,
    );
    expect(() => parseQuery("bare")).toThrow("the query option 'bare'");
    expect(() => parseQuery("toString=1")).toThrow("the query option 'toString'");
  });

  it("names unsupported filters and literals", () => {
    expect(() => parseQuery("$filter=name ne 'x'")).toThrow(
      `The fake Web API does not support the filter 'name ne 'x''. ${SUPPORTED}`,
    );
    expect(() => parseQuery("$filter=a eq 1 or b eq 2")).toThrow(
      `does not support the filter 'a eq 1 or b eq 2'`,
    );
    expect(() => parseQuery("$filter=a eq 1 and")).toThrow("the filter 'a eq 1 and'");
    expect(() => parseQuery("$filter=a eq abc")).toThrow(
      `does not support the literal 'abc'. ${SUPPORTED}`,
    );
    expect(() => parseQuery("$filter=a eq toString")).toThrow("the literal 'toString'");
  });
});

describe("matchesFilter", () => {
  const cond = (value: string | number | boolean | null, isGuid = false) => ({
    field: "f",
    value,
    isGuid,
  });

  it("matches null against null and undefined only", () => {
    expect(matchesFilter({ f: null }, [cond(null)])).toBe(true);
    expect(matchesFilter({}, [cond(null)])).toBe(true);
    expect(matchesFilter({ f: "x" }, [cond(null)])).toBe(false);
    expect(matchesFilter({ f: 0 }, [cond(null)])).toBe(false);
  });

  it("compares guids ignoring braces and case", () => {
    const id = GUID.toLowerCase();
    expect(matchesFilter({ f: `{${GUID}}` }, [cond(id, true)])).toBe(true);
    expect(matchesFilter({ f: "other" }, [cond(id, true)])).toBe(false);
    expect(matchesFilter({ f: 5 }, [cond(id, true)])).toBe(false);
  });

  it("compares text case-insensitively and other values strictly", () => {
    expect(matchesFilter({ f: "ABC" }, [cond("abc")])).toBe(true);
    expect(matchesFilter({ f: "abd" }, [cond("abc")])).toBe(false);
    expect(matchesFilter({ f: 1 }, [cond("1")])).toBe(false);
    expect(matchesFilter({ f: "5" }, [cond(5)])).toBe(false);
    expect(matchesFilter({ f: 5 }, [cond(5)])).toBe(true);
    expect(matchesFilter({ f: 6 }, [cond(5)])).toBe(false);
    expect(matchesFilter({ f: true }, [cond(true)])).toBe(true);
  });

  it("requires every condition", () => {
    const filter = [cond(1), { field: "g", value: 2, isGuid: false }];
    expect(matchesFilter({ f: 1, g: 2 }, filter)).toBe(true);
    expect(matchesFilter({ f: 1, g: 3 }, filter)).toBe(false);
    expect(matchesFilter({ f: 1 }, [])).toBe(true);
  });
});

describe("project", () => {
  const record = { id: "1", name: "a", city: "b", nested: { x: 1 } };

  it("clones the whole record without a selection", () => {
    const copy = project(record, undefined, "id");
    expect(copy).toEqual(record);
    expect(Reflect.get(copy, "nested")).not.toBe(record.nested);
  });

  it("keeps the primary key and selected existing columns only", () => {
    expect(project(record, ["name", "missing"], "id")).toStrictEqual({ id: "1", name: "a" });
    expect(project({ name: "a" }, ["name"], "id")).toStrictEqual({ name: "a" });
  });
});

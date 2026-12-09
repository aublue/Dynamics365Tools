// SPDX-License-Identifier: MIT
import { beforeEach, describe, expect, it } from "vitest";
import {
  DUPLICATE_RECORD,
  FakeWebApi,
  RECORD_NOT_FOUND,
  XrmFakeError,
  XrmWebApiError,
} from "../src/index.ts";

const CONTOSO = "aaaaaaaa-0000-0000-0000-000000000001";
const FABRIKAM = "aaaaaaaa-0000-0000-0000-000000000002";
const PARENT = "bbbbbbbb-0000-0000-0000-000000000001";

let api: FakeWebApi;

beforeEach(() => {
  api = new FakeWebApi();
  api.addRecord("account", {
    accountid: CONTOSO,
    name: "Contoso",
    revenue: 100,
    active: true,
    _parentaccountid_value: PARENT,
    description: null,
  });
  api.addRecord("account", {
    accountid: FABRIKAM,
    name: "Fabrikam's",
    revenue: 200,
    active: false,
  });
});

describe("seeding and inspection", () => {
  it("stores records under a normalized primary key and generates missing ids", () => {
    const generated = api.addRecord("contact", { fullname: "Yvonne" });

    expect(api.getRecord("contact", generated)).toEqual({
      contactid: generated,
      fullname: "Yvonne",
    });
    expect(api.getRecord("account", `{${CONTOSO.toUpperCase()}}`)?.["name"]).toBe("Contoso");
    expect(api.getRecord("account", PARENT)).toBeUndefined();
    expect(api.getRecords("account")).toHaveLength(2);
    expect(api.getRecords("lead")).toEqual([]);
  });

  it("does not count seeding as a call", () => {
    expect(api.calls).toEqual([]);
    expect(api.callCount("createRecord")).toBe(0);
  });
});

describe("retrieveRecord", () => {
  it("returns a copy of the record", async () => {
    const record = await api.retrieveRecord("account", CONTOSO);
    record["name"] = "Changed";

    expect(api.getRecord("account", CONTOSO)?.["name"]).toBe("Contoso");
  });

  it("returns the selected columns plus the primary key", async () => {
    expect(await api.retrieveRecord("account", CONTOSO, "?$select=name,revenue,missing")).toEqual({
      accountid: CONTOSO,
      name: "Contoso",
      revenue: 100,
    });
  });

  it("rejects missing records with the not-found error code", async () => {
    const error: unknown = await api.retrieveRecord("account", PARENT).then(
      () => undefined,
      (reason: unknown) => reason,
    );

    expect(error).toBeInstanceOf(XrmWebApiError);
    expect((error as XrmWebApiError).errorCode).toBe(RECORD_NOT_FOUND);
  });

  it("rejects unsupported query options with a clear error", async () => {
    await expect(
      api.retrieveRecord("account", CONTOSO, "?$expand=primarycontactid"),
    ).rejects.toThrow("The fake Web API does not support the query option '$expand'.");
  });
});

describe("retrieveMultipleRecords", () => {
  const names = async (options?: string): Promise<unknown[]> =>
    (await api.retrieveMultipleRecords("account", options)).entities.map(
      (record) => record["name"],
    );

  it("returns all records without options", async () => {
    expect(await names()).toEqual(["Contoso", "Fabrikam's"]);
    expect(await names("")).toEqual(["Contoso", "Fabrikam's"]);
  });

  it("filters with eq on text case-insensitively, including escaped quotes", async () => {
    expect(await names("?$filter=name eq 'contoso'")).toEqual(["Contoso"]);
    expect(await names("?$filter=name eq 'Fabrikam''s'")).toEqual(["Fabrikam's"]);
  });

  it("filters on numbers, booleans, null and GUIDs joined with and", async () => {
    expect(await names("?$filter=revenue eq 200")).toEqual(["Fabrikam's"]);
    expect(await names("?$filter=revenue eq 100.0")).toEqual(["Contoso"]);
    expect(await names("?$filter=active eq true and revenue eq 100")).toEqual(["Contoso"]);
    expect(await names("?$filter=active eq false")).toEqual(["Fabrikam's"]);
    expect(await names("?$filter=description eq null")).toEqual(["Contoso", "Fabrikam's"]);
    expect(await names(`?$filter=_parentaccountid_value eq ${PARENT.toUpperCase()}`)).toEqual([
      "Contoso",
    ]);
    expect(await names(`$filter=accountid eq {${FABRIKAM}} AND name eq 'Fabrikam''s'`)).toEqual([
      "Fabrikam's",
    ]);
  });

  it("compares GUID literals only with text columns", async () => {
    expect(await names(`?$filter=revenue eq ${PARENT}`)).toEqual([]);
  });

  it("decodes URL-encoded options and combines $select and $top", async () => {
    const result = await api.retrieveMultipleRecords(
      "account",
      "?$select=name&$filter=revenue%20eq%20200&$top=1",
    );

    expect(result.entities).toEqual([{ accountid: FABRIKAM, name: "Fabrikam's" }]);
    expect(await names("?$top=1")).toEqual(["Contoso"]);
  });

  it("returns an empty result for unknown tables", async () => {
    expect((await api.retrieveMultipleRecords("lead")).entities).toEqual([]);
  });

  it.each([
    ["?$orderby=name", "the query option '$orderby'"],
    ["?fetchXml=%3Cfetch%2F%3E", "the query option 'fetchXml'"],
    ["?$filter=name ne 'x'", "the filter 'name ne 'x''"],
    ["?$filter=contains(name,'x')", "the filter"],
    ["?$filter=name eq 'x' or name eq 'y'", "the filter"],
    ["?$filter=revenue eq 1e5", "the literal '1e5'"],
    ["?$top=abc", "$top=abc"],
    ["?toString", "the query option 'toString'"],
  ])("rejects %s with a clear error", async (options, detail) => {
    const error: unknown = await api.retrieveMultipleRecords("account", options).then(
      () => undefined,
      (reason: unknown) => reason,
    );

    expect(error).toBeInstanceOf(XrmFakeError);
    expect((error as Error).message).toContain(`The fake Web API does not support ${detail}`);
    expect((error as Error).message).toContain("Supported: $select, $filter");
  });

  it("throws instead of paging when more records match than the page size", async () => {
    await expect(api.retrieveMultipleRecords("account", undefined, 1)).rejects.toThrow(
      "Paging (2 results, page size 1) in retrieveMultipleRecords is not supported",
    );
    expect((await api.retrieveMultipleRecords("account", undefined, 2)).entities).toHaveLength(2);
  });
});

describe("create, update and delete", () => {
  it("creates records with generated or given ids", async () => {
    const created = await api.createRecord("contact", { fullname: "Yvonne" });
    const withId = await api.createRecord("contact", { contactid: PARENT, fullname: "Given" });

    expect(created.entityType).toBe("contact");
    expect(api.getRecord("contact", created.id)?.["fullname"]).toBe("Yvonne");
    expect(withId.id).toBe(PARENT);
  });

  it("rejects duplicate ids", async () => {
    const error: unknown = await api.createRecord("account", { accountid: CONTOSO }).then(
      () => undefined,
      (reason: unknown) => reason,
    );

    expect((error as XrmWebApiError).errorCode).toBe(DUPLICATE_RECORD);
  });

  it("updates existing records and rejects missing ones", async () => {
    expect(await api.updateRecord("account", `{${CONTOSO}}`, { revenue: 150 })).toEqual({
      entityType: "account",
      id: CONTOSO,
    });
    expect(api.getRecord("account", CONTOSO)?.["revenue"]).toBe(150);
    await expect(api.updateRecord("account", PARENT, {})).rejects.toThrow("does not exist");
  });

  it("deletes existing records and rejects missing ones", async () => {
    expect(await api.deleteRecord("account", CONTOSO)).toBe(CONTOSO);
    expect(api.getRecord("account", CONTOSO)).toBeUndefined();
    await expect(api.deleteRecord("account", CONTOSO)).rejects.toThrow(XrmWebApiError);
  });
});

describe("call tracking and failure injection", () => {
  it("counts and logs calls per operation", async () => {
    await api.retrieveRecord("account", CONTOSO, "?$select=name");
    await api.retrieveMultipleRecords("account");
    await api.retrieveMultipleRecords("account", "?$top=1");
    await api.createRecord("contact", { fullname: "A" });

    expect(api.callCount("retrieveMultipleRecords")).toBe(2);
    expect(api.callCount("retrieveRecord")).toBe(1);
    expect(api.callCount("deleteRecord")).toBe(0);
    expect(api.calls[0]).toEqual({
      operation: "retrieveRecord",
      entityName: "account",
      id: CONTOSO,
      options: "?$select=name",
    });
    expect(api.calls[1]).toEqual({ operation: "retrieveMultipleRecords", entityName: "account" });
  });

  it("fails the next call of an operation and then recovers", async () => {
    api.failNext("retrieveRecord");
    api.failNext("retrieveRecord", new Error("second"));

    await expect(api.retrieveRecord("account", CONTOSO)).rejects.toThrow(
      "Injected failure of retrieveRecord.",
    );
    await expect(api.retrieveRecord("account", CONTOSO)).rejects.toThrow("second");
    await expect(api.retrieveRecord("account", CONTOSO)).resolves.toBeDefined();
    expect(api.callCount("retrieveRecord")).toBe(3);
  });

  it("does not change the store when a call fails", async () => {
    api.failNext("deleteRecord");

    await expect(api.deleteRecord("account", CONTOSO)).rejects.toThrow(XrmWebApiError);
    expect(api.getRecord("account", CONTOSO)).toBeDefined();
  });
});

describe("exact call log", () => {
  it("records every operation with exactly its arguments", async () => {
    await api.createRecord("contact", { fullname: "A", contactid: PARENT });
    await api.updateRecord("account", CONTOSO, { name: "New" });
    await api.deleteRecord("account", FABRIKAM);
    await api.retrieveRecord("account", CONTOSO);
    await api.retrieveMultipleRecords("account", "?$top=1");
    await api.execute().catch(() => undefined);
    await api.executeMultiple().catch(() => undefined);

    expect(api.calls).toStrictEqual([
      {
        operation: "createRecord",
        entityName: "contact",
        data: { fullname: "A", contactid: PARENT },
      },
      { operation: "updateRecord", entityName: "account", id: CONTOSO, data: { name: "New" } },
      { operation: "deleteRecord", entityName: "account", id: FABRIKAM },
      { operation: "retrieveRecord", entityName: "account", id: CONTOSO },
      { operation: "retrieveMultipleRecords", entityName: "account", options: "?$top=1" },
      { operation: "execute" },
      { operation: "executeMultiple" },
    ]);
  });

  it("omits options that were not passed", async () => {
    await api.retrieveMultipleRecords("account");
    await api.retrieveRecord("account", CONTOSO);

    expect(api.calls).toStrictEqual([
      { operation: "retrieveMultipleRecords", entityName: "account" },
      { operation: "retrieveRecord", entityName: "account", id: CONTOSO },
    ]);
  });

  it("reports duplicates with the entity and id", async () => {
    await expect(api.createRecord("account", { accountid: CONTOSO })).rejects.toThrow(
      `A account record with id ${CONTOSO} already exists.`,
    );
  });
});

describe("paging limit and copies", () => {
  it("allows result sets up to the page size", async () => {
    await expect(api.retrieveMultipleRecords("account", undefined, 2)).resolves.toBeDefined();
    await expect(api.retrieveMultipleRecords("account", undefined, 3)).resolves.toBeDefined();
    await expect(api.retrieveMultipleRecords("account", undefined, 1)).rejects.toThrow(
      "Paging (2 results, page size 1) in retrieveMultipleRecords is not supported",
    );
  });

  it("hands out copies of stored records", () => {
    for (const record of api.getRecords("account")) {
      record["name"] = "changed";
    }
    const single = api.getRecord("account", CONTOSO) ?? {};
    single["name"] = "changed";

    expect(api.getRecord("account", CONTOSO)?.["name"]).toBe("Contoso");
    expect(api.getRecords("account").map((r) => r["name"])).toEqual(["Contoso", "Fabrikam's"]);
  });
});

describe("other members", () => {
  it("exposes itself as online and offline API", () => {
    expect(api.online).toBe(api);
    expect(api.offline).toBe(api);
    expect(api.isAvailableOffline()).toBe(false);
  });

  it("rejects execute and executeMultiple", async () => {
    await expect(api.execute()).rejects.toThrow("Xrm.WebApi.online.execute is not supported");
    await expect(api.executeMultiple()).rejects.toThrow(
      "Xrm.WebApi.online.executeMultiple is not supported",
    );
    expect(api.callCount("execute")).toBe(1);
  });
});

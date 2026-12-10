// SPDX-License-Identifier: MIT
import { D365Exception } from "@d365tools/errors";
import { FakeWebApi } from "@d365tools/xrm-fake";
import { describe, expect, it } from "vitest";
import { FORMATTED_VALUES_PREFER, bindLookup, createFilters } from "../src/index.ts";
import { ID, accountTable, clientFor, contactTable, scriptedTransport } from "./fixtures.ts";

const f = createFilters(accountTable);
const OTHER = "11111111-2222-3333-4444-555555555555";

async function failure(promise: Promise<unknown>): Promise<D365Exception> {
  try {
    await promise;
  } catch (error) {
    return error as D365Exception;
  }
  throw new Error("expected a failure");
}

describe("retrieve", () => {
  it("builds $select, maps lookups and returns requested properties only", async () => {
    const transport = scriptedTransport([], {
      name: "Contoso",
      _primarycontactid_value: OTHER,
      revenue: null,
      ignored: 1,
    });
    const { client } = clientFor(transport);
    const record = await client.retrieve(accountTable, `{${ID.toUpperCase()}}`, [
      "name",
      "primarycontactid",
      "revenue",
    ]);
    expect(transport.retrieveRecord).toHaveBeenCalledWith(
      "account",
      ID,
      "?$select=name,_primarycontactid_value,revenue",
      undefined,
    );
    expect(record).toEqual({
      name: "Contoso",
      primarycontactid: OTHER,
      revenue: null,
      $formatted: {},
      $expanded: {},
    });
  });

  it("turns missing values into null", async () => {
    const { client } = clientFor(scriptedTransport([], {}));
    expect((await client.retrieve(accountTable, ID, ["name"])).name).toBeNull();
  });

  it("requires columns and valid ids before sending anything", async () => {
    const transport = scriptedTransport();
    const { client, counter } = clientFor(transport);
    expect((await failure(client.retrieve(accountTable, ID, []))).errorCode).toBe(
      "webapi.invalidArgument",
    );
    expect((await failure(client.retrieve(accountTable, "nope", ["name"]))).errorCode).toBe(
      "webapi.invalidArgument",
    );
    expect(counter.total).toBe(0);
    expect(transport.retrieveRecord).not.toHaveBeenCalled();
  });

  it("returns formatted values only when asked and sends the Prefer value", async () => {
    const raw = {
      statuscode: 1,
      name: "A",
      "name@OData.Community.Display.V1.FormattedValue": "Display A",
      "revenue@OData.Community.Display.V1.FormattedValue": 5,
    };
    const transport = scriptedTransport([], raw);
    const { client } = clientFor(transport);
    const plain = await client.retrieve(accountTable, ID, ["name", "revenue"]);
    expect(plain.$formatted).toEqual({});
    const withFormatted = await client.retrieve(accountTable, ID, ["name", "revenue"], {
      formattedValues: true,
    });
    expect(withFormatted.$formatted).toEqual({ name: "Display A" });
    expect(transport.retrieveRecord).toHaveBeenLastCalledWith(
      "account",
      ID,
      "?$select=name,revenue",
      FORMATTED_VALUES_PREFER,
    );
  });

  it("expands navigation properties", async () => {
    const transport = scriptedTransport([], {
      name: "A",
      contact_customer_accounts: [{ fullname: "X" }],
    });
    const { client } = clientFor(transport);
    const record = await client.retrieve(accountTable, ID, ["name"], {
      expand: [
        { navigation: "contact_customer_accounts", columns: ["fullname"] },
        { navigation: "missing" },
      ],
    });
    expect(transport.retrieveRecord).toHaveBeenCalledWith(
      "account",
      ID,
      "?$select=name&$expand=contact_customer_accounts($select=fullname),missing",
      undefined,
    );
    expect(record.$expanded).toEqual({
      contact_customer_accounts: [{ fullname: "X" }],
      missing: null,
    });
  });
});

describe("retrieveMultiple", () => {
  const page = (names: string[], nextLink?: string) => ({
    entities: names.map((name) => ({ name })),
    ...(nextLink === undefined ? {} : { nextLink }),
  });

  it("builds the whole query", async () => {
    const transport = scriptedTransport([page(["a"])]);
    const { client } = clientFor(transport);
    const records = await client.retrieveMultiple(accountTable, {
      columns: ["name"],
      filter: f.and(f.eq("name", "O'Neil"), f.gt("revenue", 1)),
      orderBy: [
        { field: "name", descending: true },
        { field: "primarycontactid" },
        { field: "revenue", descending: false },
      ],
      top: 10,
      maxPageSize: 5,
    });
    expect(records.map((r) => r.name)).toEqual(["a"]);
    expect(transport.retrieveMultipleRecords).toHaveBeenCalledWith(
      "account",
      "?$select=name&$filter=(name eq 'O''Neil' and revenue gt 1)&$orderby=name desc,_primarycontactid_value,revenue&$top=10",
      5,
      undefined,
    );
  });

  it("omits optional parts that are empty", async () => {
    const transport = scriptedTransport([page([])]);
    const { client } = clientFor(transport);
    await client.retrieveMultiple(accountTable, { columns: ["name"], orderBy: [], expand: [] });
    expect(transport.retrieveMultipleRecords).toHaveBeenCalledWith(
      "account",
      "?$select=name",
      undefined,
      undefined,
    );
  });

  it("follows @odata.nextLink until the last page", async () => {
    const base = "https://org.crm.dynamics.com/api/data/v9.2/accounts";
    const transport = scriptedTransport([
      page(["a", "b"], `${base}?$select=name&$skiptoken=%3Ccookie%3E1`),
      page(["c"], `${base}?$select=name&$skiptoken=%3Ccookie%3E2`),
      page(["d"]),
    ]);
    const { client, counter } = clientFor(transport);
    const records = await client.retrieveMultiple(accountTable, {
      columns: ["name"],
      maxPageSize: 2,
      formattedValues: true,
    });
    expect(records.map((r) => r.name)).toEqual(["a", "b", "c", "d"]);
    expect(transport.retrieveMultipleRecords.mock.calls.map((c) => [c[1], c[2], c[3]])).toEqual([
      ["?$select=name", 2, FORMATTED_VALUES_PREFER],
      ["?$select=name&$skiptoken=%3Ccookie%3E1", 2, FORMATTED_VALUES_PREFER],
      ["?$select=name&$skiptoken=%3Ccookie%3E2", 2, FORMATTED_VALUES_PREFER],
    ]);
    expect(counter.count("retrieveMultiple")).toBe(3);
  });

  it("lets callers stop paging early", async () => {
    const transport = scriptedTransport([page(["a"], "https://x/y?$skiptoken=1"), page(["b"])]);
    const { client } = clientFor(transport);
    for await (const records of client.retrievePages(accountTable, { columns: ["name"] })) {
      expect(records.map((r) => r.name)).toEqual(["a"]);
      break;
    }
    expect(transport.retrieveMultipleRecords).toHaveBeenCalledTimes(1);
  });

  it.each([
    ["no query string", "https://x/y"],
    ["an empty query string", "https://x/y?"],
    ["the link it just used", "https://x/y?$select=name"],
  ])("rejects a nextLink with %s", async (_name, link) => {
    const transport = scriptedTransport([page(["a"], link)]);
    const { client } = clientFor(transport);
    const error = await failure(client.retrieveMultiple(accountTable, { columns: ["name"] }));
    expect(error.errorCode).toBe("webapi.invalidResponse");
  });

  it("treats an empty nextLink as the last page", async () => {
    const { client } = clientFor(scriptedTransport([page(["a"], "")]));
    expect(await client.retrieveMultiple(accountTable, { columns: ["name"] })).toHaveLength(1);
  });

  it.each([0, -1, 1.5, Number.NaN])("rejects top = %s", async (top) => {
    const { client } = clientFor(scriptedTransport());
    const error = await failure(client.retrieveMultiple(accountTable, { columns: ["name"], top }));
    expect(error.errorCode).toBe("webapi.invalidArgument");
  });

  it("rejects unsafe expand names and unknown order fields", async () => {
    const { client } = clientFor(scriptedTransport());
    for (const expand of [
      { navigation: "a b" },
      { navigation: "a", columns: ["x)&$top=1"] },
      { navigation: "1a" },
    ]) {
      const error = await failure(
        client.retrieveMultiple(accountTable, { columns: ["name"], expand: [expand] }),
      );
      expect(error.errorCode).toBe("webapi.invalidArgument");
    }
    const unknown = await failure(
      client.retrieveMultiple(accountTable, {
        columns: ["name"],
        orderBy: [{ field: "x" as "name" }],
      }),
    );
    expect(unknown.errorCode).toBe("webapi.invalidArgument");
  });
});

describe("writes", () => {
  it("creates with column names, dates and lookup bindings", async () => {
    const transport = scriptedTransport();
    const { client } = clientFor(transport);
    const id = await client.create(accountTable, {
      name: "Contoso",
      createdon: new Date("2026-01-01T00:00:00Z") as unknown as string,
      primarycontactid: bindLookup(contactTable, `{${OTHER.toUpperCase()}}`),
    });
    expect(id).toBe(ID);
    expect(transport.createRecord).toHaveBeenCalledWith("account", {
      name: "Contoso",
      createdon: "2026-01-01T00:00:00.000Z",
      "primarycontactid@odata.bind": `/contacts(${OTHER})`,
    });
  });

  it("uses the navigation name for the binding key and clears lookups with null", async () => {
    const transport = scriptedTransport();
    const { client } = clientFor(transport);
    await client.update(contactTable, `{${ID}}`, {
      parentcustomerid: bindLookup(accountTable, ID),
    });
    await client.update(contactTable, ID, { parentcustomerid: null, fullname: null });
    expect(transport.updateRecord).toHaveBeenNthCalledWith(1, "contact", ID, {
      "parentcustomerid_account@odata.bind": `/accounts(${ID})`,
    });
    expect(transport.updateRecord).toHaveBeenNthCalledWith(2, "contact", ID, {
      "parentcustomerid_account@odata.bind": null,
      fullname: null,
    });
  });

  it("rejects raw ids for lookups, empty values and unknown properties", async () => {
    const transport = scriptedTransport();
    const { client, counter } = clientFor(transport);
    const bad = [
      client.create(accountTable, { primarycontactid: OTHER }),
      client.create(accountTable, {}),
      client.update(accountTable, ID, { nope: 1 } as never),
      client.update(accountTable, "bad", { name: "x" }),
      client.delete(accountTable, "bad"),
    ];
    for (const promise of bad) {
      expect((await failure(promise)).errorCode).toBe("webapi.invalidArgument");
    }
    expect(counter.total).toBe(0);
    expect(() => bindLookup(accountTable, "bad")).toThrow(D365Exception);
  });

  it("deletes", async () => {
    const transport = scriptedTransport();
    const { client, counter } = clientFor(transport);
    await client.delete(accountTable, `{${ID.toUpperCase()}}`);
    expect(transport.deleteRecord).toHaveBeenCalledWith("account", ID);
    expect(counter.count("delete")).toBe(1);
  });
});

describe("against the Xrm fake", () => {
  it("round-trips a record through create, retrieve, update and delete", async () => {
    const fake = new FakeWebApi();
    const { client } = clientFor(fake);
    const id = await client.create(accountTable, { name: "Contoso", revenue: 5 });
    expect(await client.retrieve(accountTable, id, ["name", "revenue"])).toMatchObject({
      name: "Contoso",
      revenue: 5,
    });
    await client.update(accountTable, id, { name: "Fabrikam" });
    expect((await client.retrieve(accountTable, id, ["name"])).name).toBe("Fabrikam");
    const found = await client.retrieveMultiple(accountTable, {
      columns: ["name"],
      filter: f.eq("name", "Fabrikam"),
    });
    expect(found.map((r) => r.name)).toEqual(["Fabrikam"]);
    await client.delete(accountTable, id);
    const error = await failure(client.retrieve(accountTable, id, ["name"]));
    expect(error.errorCode).toBe("webapi.notFound");
    expect(error.error.params).toEqual({ table: "account" });
  });
});

// SPDX-License-Identifier: MIT
import { D365Exception } from "@d365tools/errors";
import { describe, expect, it } from "vitest";
import { FORMATTED_VALUES_PREFER, bindLookup } from "../src/index.ts";
import { ID, accountTable, clientFor, contactTable, scriptedTransport } from "./fixtures.ts";

async function argumentOf(promise: Promise<unknown>): Promise<string | undefined> {
  try {
    await promise;
  } catch (error) {
    const { key, params } = (error as D365Exception).error;
    return `${key}:${String(params["argument"] ?? "")}`;
  }
  return undefined;
}

describe("names of invalid arguments", () => {
  it.each([
    ["columns", (c: ReturnType<typeof clientFor>["client"]) => c.retrieve(accountTable, ID, [])],
    ["id", (c: ReturnType<typeof clientFor>["client"]) => c.retrieve(accountTable, "x", ["name"])],
    ["id", (c: ReturnType<typeof clientFor>["client"]) => c.delete(accountTable, "x")],
    [
      "id",
      (c: ReturnType<typeof clientFor>["client"]) => c.update(accountTable, "x", { name: "a" }),
    ],
    [
      "top",
      (c: ReturnType<typeof clientFor>["client"]) =>
        c.retrieveMultiple(accountTable, { columns: ["name"], top: 0 }),
    ],
    [
      "expand",
      (c: ReturnType<typeof clientFor>["client"]) =>
        c.retrieveMultiple(accountTable, { columns: ["name"], expand: [{ navigation: "a b" }] }),
    ],
    [
      "expand",
      (c: ReturnType<typeof clientFor>["client"]) =>
        c.retrieveMultiple(accountTable, {
          columns: ["name"],
          expand: [{ navigation: "ok", columns: ["a", "b c"] }],
        }),
    ],
    [
      "field",
      (c: ReturnType<typeof clientFor>["client"]) =>
        c.retrieveMultiple(accountTable, { columns: ["nope" as "name"] }),
    ],
    [
      "lookup",
      (c: ReturnType<typeof clientFor>["client"]) =>
        c.create(accountTable, { primarycontactid: ID }),
    ],
    ["values", (c: ReturnType<typeof clientFor>["client"]) => c.create(accountTable, {})],
  ])("reports %s", async (name, call) => {
    const { client } = clientFor(scriptedTransport());
    expect(await argumentOf(call(client))).toBe(`webapi.invalidArgument:${name}`);
  });
});

describe("request details", () => {
  it("counts every kind of request under its own name", async () => {
    const { client, counter } = clientFor(scriptedTransport());
    await client.create(accountTable, { name: "a" });
    await client.retrieve(accountTable, ID, ["name"]);
    await client.update(accountTable, ID, { name: "b" });
    await client.retrieveMultiple(accountTable, { columns: ["name"] });
    await client.delete(accountTable, ID);
    expect(
      ["create", "retrieve", "update", "retrieveMultiple", "delete"].map((o) =>
        counter.count(o as "create"),
      ),
    ).toEqual([1, 1, 1, 1, 1]);
    expect(counter.total).toBe(5);
  });

  it("returns formatted values and expanded data from retrieveMultiple", async () => {
    const transport = scriptedTransport([
      {
        entities: [
          {
            name: "A",
            "name@OData.Community.Display.V1.FormattedValue": "Display",
            owner: { fullname: "X" },
          },
        ],
      },
    ]);
    const { client } = clientFor(transport);
    const [record] = await client.retrieveMultiple(accountTable, {
      columns: ["name"],
      formattedValues: true,
      expand: [{ navigation: "owner", columns: ["fullname", "title"] }],
    });
    expect(record?.$formatted).toEqual({ name: "Display" });
    expect(record?.$expanded).toEqual({ owner: { fullname: "X" } });
    expect(transport.retrieveMultipleRecords).toHaveBeenCalledWith(
      "account",
      "?$select=name&$expand=owner($select=fullname,title)",
      undefined,
      FORMATTED_VALUES_PREFER,
    );
  });

  it("leaves formatted values and expansions out by default", async () => {
    const transport = scriptedTransport([
      {
        entities: [{ name: "A", "name@OData.Community.Display.V1.FormattedValue": "Display" }],
      },
    ]);
    const { client } = clientFor(transport);
    const [record] = await client.retrieveMultiple(accountTable, { columns: ["name"] });
    expect(record).toStrictEqual({ name: "A", $formatted: {}, $expanded: {} });
  });

  it("accepts top = 1", async () => {
    const transport = scriptedTransport();
    const { client } = clientFor(transport);
    await client.retrieveMultiple(accountTable, { columns: ["name"], top: 1 });
    expect(transport.retrieveMultipleRecords).toHaveBeenCalledWith(
      "account",
      "?$select=name&$top=1",
      undefined,
      undefined,
    );
  });

  it("keeps a question mark inside the next link query", async () => {
    const transport = scriptedTransport([
      { entities: [], nextLink: "https://x/y?$skiptoken=a?b" },
      { entities: [] },
    ]);
    const { client } = clientFor(transport);
    await client.retrieveMultiple(accountTable, { columns: ["name"] });
    expect(transport.retrieveMultipleRecords).toHaveBeenLastCalledWith(
      "account",
      "?$skiptoken=a?b",
      undefined,
      undefined,
    );
  });

  it("writes the binding of an update to the contact table", async () => {
    const transport = scriptedTransport();
    const { client } = clientFor(transport);
    await client.update(accountTable, ID, { primarycontactid: bindLookup(contactTable, ID) });
    expect(transport.updateRecord).toHaveBeenCalledWith("account", ID, {
      "primarycontactid@odata.bind": `/contacts(${ID})`,
    });
  });
});

// SPDX-License-Identifier: MIT
import { createContainer } from "@d365tools/di";
import { BufferingLogger, LoggerToken } from "@d365tools/logging";
import {
  WebApiTokens,
  registerWebApi,
  type IWebApiTransport,
  type TableDescriptor,
} from "@d365tools/webapi";
import { describe, expect, it } from "vitest";
import { createContext } from "../src/index.ts";

interface Account {
  accountid: string;
  name: string | null;
}

const accounts: TableDescriptor<Account> = {
  logicalName: "account",
  entitySetName: "accounts",
  fields: {
    accountid: { column: "accountid", kind: "guid" },
    name: { column: "name", kind: "string" },
  },
};

describe("context.webAPI", () => {
  it("satisfies the Web API client transport interface", () => {
    const context = createContext({});
    const transport: IWebApiTransport = context.webAPI;
    expect(transport).toBe(context.webAPI);
  });

  it("creates, reads, updates and deletes records", async () => {
    const { webAPI } = createContext({});
    const created = await webAPI.createRecord("account", { name: "A" });
    expect(created).toEqual({ entityType: "account", id: expect.any(String) as string });
    const read = await webAPI.retrieveRecord("account", created.id, "?$select=name");
    expect(read).toEqual({ name: "A", accountid: created.id });
    await expect(webAPI.updateRecord("account", created.id, { name: "B" })).resolves.toEqual({
      entityType: "account",
      id: created.id,
    });
    const page = await webAPI.retrieveMultipleRecords("account", "?$select=name");
    expect(page).toEqual({ entities: [{ name: "B", accountid: created.id }], nextLink: "" });
    await expect(webAPI.deleteRecord("account", created.id)).resolves.toEqual({
      entityType: "account",
      id: created.id,
    });
    expect(webAPI.store.getRecords("account")).toEqual([]);
  });

  it("shares its store, call log and failure injection with the Xrm fake", async () => {
    const { webAPI } = createContext({});
    const id = webAPI.store.addRecord("account", { name: "Seed" });
    await expect(webAPI.retrieveRecord("account", id)).resolves.toMatchObject({ name: "Seed" });
    webAPI.store.failNext("deleteRecord");
    await expect(webAPI.deleteRecord("account", id)).rejects.toMatchObject({
      errorCode: expect.any(Number) as number,
    });
    expect(webAPI.store.callCount("retrieveRecord")).toBe(1);
    expect(webAPI.store.callCount("deleteRecord")).toBe(1);
  });

  it("returns native promises", async () => {
    const { webAPI } = createContext({});
    expect(webAPI.createRecord("account", {})).toBeInstanceOf(Promise);
    expect(webAPI.retrieveMultipleRecords("account")).toBeInstanceOf(Promise);
    await Promise.resolve();
  });

  it("works as the transport of the Web API client", async () => {
    const { webAPI } = createContext({});
    const container = createContainer()
      .useValue(LoggerToken, new BufferingLogger())
      .useValue(WebApiTokens.Transport, webAPI);
    const client = registerWebApi(container).resolve(WebApiTokens.Client);
    const id = await client.create(accounts, { name: "Contoso" });
    expect(webAPI.store.getRecord("account", id)).toMatchObject({ name: "Contoso" });
    const loaded = await client.retrieve(accounts, id, ["name"]);
    expect(loaded.name).toBe("Contoso");
  });
});

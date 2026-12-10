// SPDX-License-Identifier: MIT
import { createContainer } from "@d365tools/di";
import { BufferingLogger, LoggerToken } from "@d365tools/logging";
import { createXrm, installXrm } from "@d365tools/xrm-fake";
import { afterEach, describe, expect, it } from "vitest";
import {
  RequestCounter,
  WebApiClient,
  WebApiTokens,
  createXrmTransport,
  registerWebApi,
} from "../src/index.ts";
import { accountTable, scriptedTransport } from "./fixtures.ts";

describe("registerWebApi", () => {
  let uninstall: (() => void) | undefined;
  afterEach(() => {
    uninstall?.();
    uninstall = undefined;
  });

  it("wires the client to the global Xrm.WebApi and a request counter by default", async () => {
    const installation = installXrm(globalThis, createXrm());
    uninstall = installation.uninstall;
    const container = createContainer().useValue(LoggerToken, new BufferingLogger());
    registerWebApi(container);
    const client = container.resolve(WebApiTokens.Client);
    expect(client).toBeInstanceOf(WebApiClient);
    await client.create(accountTable, { name: "A" });
    const observer = container.resolve(WebApiTokens.RequestObserver);
    expect(observer).toBeInstanceOf(RequestCounter);
    expect(observer).toMatchObject({ total: 1 });
    expect(installation.xrm.WebApi.callCount("createRecord")).toBe(1);
  });

  it("fails a request with a mapped error when no Xrm is available", async () => {
    const container = createContainer().useValue(LoggerToken, new BufferingLogger());
    const client = registerWebApi(container).resolve(WebApiTokens.Client);
    await expect(
      client.delete(accountTable, "0f8fad5b-d9cb-469f-a165-70867728950e"),
    ).rejects.toThrow();
  });

  it("names the missing platform API when there is no Xrm or no Xrm.WebApi", () => {
    const transport = createXrmTransport();
    const id = "0f8fad5b-d9cb-469f-a165-70867728950e";
    expect(() => transport.deleteRecord("account", id)).toThrow("Xrm.WebApi is not available.");
    Object.defineProperty(globalThis, "Xrm", { value: {}, configurable: true });
    uninstall = () => Reflect.deleteProperty(globalThis, "Xrm");
    expect(() => transport.deleteRecord("account", id)).toThrow("Xrm.WebApi is not available.");
  });

  it("reads Xrm.WebApi on every call, not when the transport is created", async () => {
    const transport = createXrmTransport();
    const installation = installXrm(globalThis, createXrm());
    uninstall = installation.uninstall;
    const created = await transport.createRecord("account", { name: "A" });
    const record = await transport.retrieveRecord("account", created.id, "?$select=name");
    expect(record).toMatchObject({ name: "A" });
    await transport.updateRecord("account", created.id, { name: "B" });
    const page = await transport.retrieveMultipleRecords("account", "?$select=name", 10);
    expect(page.entities).toMatchObject([{ name: "B" }]);
    await transport.deleteRecord("account", created.id);
    expect(installation.xrm.WebApi.getRecords("account")).toEqual([]);
  });

  it("keeps a transport and observer registered before", async () => {
    const transport = scriptedTransport();
    const seen: string[] = [];
    const container = createContainer()
      .useValue(LoggerToken, new BufferingLogger())
      .useValue(WebApiTokens.Transport, transport)
      .useValue(WebApiTokens.RequestObserver, { onRequest: (i) => seen.push(i.operation) });
    await registerWebApi(container)
      .resolve(WebApiTokens.Client)
      .delete(accountTable, "0f8fad5b-d9cb-469f-a165-70867728950e");
    expect(seen).toEqual(["delete"]);
  });
});

describe("RequestCounter", () => {
  it("counts per operation, in total, and resets", () => {
    const counter = new RequestCounter();
    counter.onRequest({ operation: "create", table: "a" });
    counter.onRequest({ operation: "create", table: "a" });
    counter.onRequest({ operation: "update", table: "a" });
    expect([counter.total, counter.count("create"), counter.count("update")]).toEqual([3, 2, 1]);
    expect(counter.count("delete")).toBe(0);
    counter.reset();
    expect([counter.total, counter.count("create")]).toEqual([0, 0]);
  });
});

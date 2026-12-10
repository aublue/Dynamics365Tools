// SPDX-License-Identifier: MIT
import { createContainer } from "@d365tools/di";
import { Tokens } from "@d365tools/form-runtime";
import { BufferingLogger } from "@d365tools/logging";
import { FakeWebApi } from "@d365tools/xrm-fake";
import { describe, expect, it } from "vitest";
import { RequestCounter, WebApiClient, WebApiTokens, registerWebApi } from "../src/index.ts";
import { accountTable, scriptedTransport } from "./fixtures.ts";

describe("registerWebApi", () => {
  it("wires the client to Xrm.WebApi and a request counter by default", async () => {
    const container = createContainer()
      .useValue(Tokens.Logger, new BufferingLogger())
      .useValue(Tokens.WebApi, new FakeWebApi());
    registerWebApi(container);
    const client = container.resolve(WebApiTokens.Client);
    expect(client).toBeInstanceOf(WebApiClient);
    await client.create(accountTable, { name: "A" });
    const observer = container.resolve(WebApiTokens.RequestObserver);
    expect(observer).toBeInstanceOf(RequestCounter);
    expect(observer).toMatchObject({ total: 1 });
  });

  it("keeps a transport and observer registered before", async () => {
    const transport = scriptedTransport();
    const seen: string[] = [];
    const container = createContainer()
      .useValue(Tokens.Logger, new BufferingLogger())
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

// SPDX-License-Identifier: MIT
import { D365Exception } from "@d365tools/errors";
import { Translator, StaticLanguageProvider, createCatalog } from "@d365tools/i18n";
import { describe, expect, it } from "vitest";
import { webApiMessages } from "../src/index.ts";
import { ID, accountTable, clientFor, scriptedTransport } from "./fixtures.ts";

async function mapped(rejection: unknown) {
  const transport = scriptedTransport();
  transport.retrieveRecord.mockRejectedValue(rejection);
  const { client, logger } = clientFor(transport);
  try {
    await client.retrieve(accountTable, ID, ["name"]);
  } catch (error) {
    return { error: error as D365Exception, logger };
  }
  throw new Error("expected a failure");
}

describe("error mapping", () => {
  it.each([
    [{ errorCode: -2147220969, message: "x" }, "webapi.notFound", { table: "account" }],
    [{ errorCode: -2147220937 }, "webapi.duplicate", { table: "account" }],
    [{ errorCode: -2147220960 }, "webapi.accessDenied", { table: "account" }],
    [{ errorCode: -2147220989 }, "webapi.invalidRequest", { table: "account" }],
    [{ errorCode: -2147015902 }, "webapi.throttled", {}],
    [{ errorCode: -2147015903 }, "webapi.throttled", {}],
    [{ errorCode: -2147015898 }, "webapi.throttled", {}],
    [{ status: 400 }, "webapi.invalidRequest", { table: "account" }],
    [{ status: 401 }, "webapi.accessDenied", { table: "account" }],
    [{ statusCode: 403 }, "webapi.accessDenied", { table: "account" }],
    [{ status: 404 }, "webapi.notFound", { table: "account" }],
    [{ status: 409 }, "webapi.duplicate", { table: "account" }],
    [{ status: 429 }, "webapi.throttled", {}],
    [{ status: 500 }, "webapi.serverError", {}],
    [{ status: 503 }, "webapi.serverError", {}],
    [{ status: 499 }, "webapi.unexpected", {}],
    [{ errorCode: 12345 }, "webapi.unexpected", {}],
    [{ message: "network down" }, "webapi.unexpected", {}],
    [new TypeError("Failed to fetch"), "webapi.unexpected", {}],
    ["boom", "webapi.unexpected", {}],
    [null, "webapi.unexpected", {}],
  ])("maps %j to %s", async (rejection, key, params) => {
    const { error } = await mapped(rejection);
    expect(error).toBeInstanceOf(D365Exception);
    expect(error.errorCode).toBe(key);
    expect(error.error.params).toEqual(params);
    expect(error.cause).toBe(rejection);
  });

  it("prefers the error code over the status", async () => {
    const { error } = await mapped({ errorCode: -2147220969, status: 500 });
    expect(error.errorCode).toBe("webapi.notFound");
  });

  it("keeps the raw details in the log and out of the error", async () => {
    const { error, logger } = await mapped({
      errorCode: -2147220969,
      status: 404,
      message: "Account With Id = 0f8f Does Not Exist",
    });
    expect(error.message).toBe("webapi.notFound");
    expect(JSON.stringify(error.error)).not.toContain("Does Not Exist");
    expect(logger.entries).toStrictEqual([
      {
        level: "error",
        message: "webapi.requestFailed",
        context: {
          operation: "retrieve",
          table: "account",
          key: "webapi.notFound",
          errorCode: -2147220969,
          status: 404,
          detail: "Account With Id = 0f8f Does Not Exist",
        },
      },
    ]);
  });

  it("ignores values of the wrong type", async () => {
    const { error, logger } = await mapped({
      errorCode: "-2147220969",
      status: "404",
      statusCode: null,
      message: 5,
    });
    expect(error.errorCode).toBe("webapi.unexpected");
    expect(logger.entries[0]?.context).toStrictEqual({
      operation: "retrieve",
      table: "account",
      key: "webapi.unexpected",
    });
  });

  it("logs a thrown string as detail", async () => {
    const { logger } = await mapped("boom");
    expect(logger.entries[0]?.context).toMatchObject({ detail: "boom" });
    expect(logger.entries[0]?.context).not.toHaveProperty("errorCode");
  });

  it("still counts failed requests", async () => {
    const transport = scriptedTransport();
    transport.deleteRecord.mockRejectedValue({ status: 500 });
    const { client, counter } = clientFor(transport);
    await expect(client.delete(accountTable, ID)).rejects.toBeInstanceOf(D365Exception);
    expect(counter.count("delete")).toBe(1);
  });
});

describe("messages", () => {
  it("has english and german text for every key, with matching placeholders", () => {
    const catalog = createCatalog(webApiMessages);
    for (const entry of webApiMessages) {
      const en = catalog.tryGetTemplate("en", entry.key);
      const de = catalog.tryGetTemplate("de", entry.key);
      expect(en).toBeTruthy();
      expect(de).toBeTruthy();
      const names = (text: string) => [...text.matchAll(/\{(\w+)\}/g)].map((m) => m[1]).sort();
      expect(names(de ?? "")).toEqual(names(en ?? ""));
    }
  });

  it("translates a mapped error", async () => {
    const { error } = await mapped({ status: 404 });
    const translator = new Translator(
      createCatalog(webApiMessages),
      new StaticLanguageProvider("de"),
    );
    expect(translator.translate(error.error.key, error.error.params)).toBe(
      "Der Datensatz der Tabelle account wurde nicht gefunden.",
    );
  });
});

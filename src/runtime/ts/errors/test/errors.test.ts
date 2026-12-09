// SPDX-License-Identifier: MIT
import {
  createCatalog,
  defineEntry,
  StaticLanguageProvider,
  translationKey,
  Translator,
} from "@d365tools/i18n";
import { describe, expect, it } from "vitest";
import {
  D365Error,
  D365Exception,
  formatErrorMessage,
  formatErrorMessageIn,
} from "../src/index.ts";

const required = translationKey("validation.required");
const translator = new Translator(
  createCatalog([
    defineEntry(required, { en: "{field} is required.", de: "{field} ist ein Pflichtfeld." }),
  ]),
  new StaticLanguageProvider("de"),
);

describe("D365Error", () => {
  it("exposes key, code and params", () => {
    const error = new D365Error(required, { field: "Name" });

    expect(error.key).toBe(required);
    expect(error.errorCode).toBe("validation.required");
    expect(error.params).toEqual({ field: "Name" });
    expect(String(error)).toBe("validation.required");
  });

  it("copies and freezes params, defaulting to none", () => {
    const params = { field: "Name" };
    const error = new D365Error(required, params);
    params.field = "Other";

    expect(error.params["field"]).toBe("Name");
    expect(Object.isFrozen(error.params)).toBe(true);
    expect(new D365Error(required).params).toEqual({});
  });

  it("rejects an empty key", () => {
    expect(() => new D365Error("" as typeof required)).toThrow(/needs a key/);
  });
});

describe("D365Exception", () => {
  it("uses the code as message and keeps the cause", () => {
    const error = new D365Error(required);
    const cause = new Error("inner");
    const exception = new D365Exception(error, cause);

    expect(exception).toBeInstanceOf(Error);
    expect(exception.message).toBe("validation.required");
    expect(exception.errorCode).toBe("validation.required");
    expect(exception.error).toBe(error);
    expect(exception.name).toBe("D365Exception");
    expect(exception.cause).toBe(cause);
  });

  it("has no cause when none is given", () => {
    expect("cause" in new D365Exception(new D365Error(required))).toBe(false);
  });
});

describe("formatErrorMessage", () => {
  const error = new D365Error(required, { field: "Name" });

  it("formats text and code in the user language", () => {
    expect(formatErrorMessage(translator, error)).toBe(
      "Name ist ein Pflichtfeld. (validation.required)",
    );
  });

  it("formats in an explicit language", () => {
    expect(formatErrorMessageIn(translator, "en", error)).toBe(
      "Name is required. (validation.required)",
    );
    expect(formatErrorMessageIn(translator, null, error)).toBe(
      "Name is required. (validation.required)",
    );
  });

  it("returns only the code when no translation exists", () => {
    const unknown = new D365Error(translationKey("no.such"));

    expect(formatErrorMessage(translator, unknown)).toBe("no.such");
    expect(formatErrorMessageIn(translator, "de", unknown)).toBe("no.such");
  });
});

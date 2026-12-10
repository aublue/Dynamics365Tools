// SPDX-License-Identifier: MIT
import { StaticLanguageProvider, Translator, createCatalog } from "@d365tools/i18n";
import { describe, expect, it } from "vitest";
import {
  CounterService,
  DEFAULT_LIMIT,
  WARNING_SHARE,
} from "../CharacterCounter/counter-service.ts";
import { characterCounterMessages } from "../CharacterCounter/messages.ts";

function service(language = "en"): CounterService {
  return new CounterService(
    new Translator(createCatalog(characterCounterMessages), new StaticLanguageProvider(language)),
  );
}

describe("limitOf", () => {
  it("uses a positive whole number as it is", () => {
    expect(service().limitOf(1)).toBe(1);
    expect(service().limitOf(250)).toBe(250);
  });

  it("falls back to the default for anything else", () => {
    for (const bad of [null, 0, -5, 1.5, Number.NaN, Number.POSITIVE_INFINITY]) {
      expect(service().limitOf(bad)).toBe(DEFAULT_LIMIT);
    }
    expect(DEFAULT_LIMIT).toBe(100);
  });
});

describe("evaluate", () => {
  it("is ok while plenty of room is left", () => {
    expect(service().evaluate("abc", 100)).toEqual({
      length: 3,
      limit: 100,
      remaining: 97,
      level: "ok",
      message: "97 characters left",
    });
  });

  it("warns when at most a tenth of the limit is left", () => {
    expect(WARNING_SHARE).toBe(0.1);
    expect(service().evaluate("a".repeat(89), 100).level).toBe("ok");
    expect(service().evaluate("a".repeat(90), 100).level).toBe("warning");
    expect(service().evaluate("a".repeat(100), 100)).toMatchObject({
      level: "warning",
      remaining: 0,
      message: "0 characters left",
    });
  });

  it("rounds the warning threshold down for small limits", () => {
    expect(service().evaluate("a", 5).level).toBe("ok");
    expect(service().evaluate("aaaaa", 5).level).toBe("warning");
  });

  it("is over when the text is longer than the limit", () => {
    expect(service().evaluate("a".repeat(103), 100)).toEqual({
      length: 103,
      limit: 100,
      remaining: -3,
      level: "over",
      message: "3 characters too many",
    });
  });

  it("counts UTF-16 code units", () => {
    expect(service().evaluate("\u{1F600}", 10).length).toBe(2);
  });

  it("translates the messages", () => {
    expect(service("de").evaluate("a", 5).message).toBe("Noch 4 Zeichen frei");
    expect(service("de").evaluate("aaaaaaa", 5).message).toBe("2 Zeichen zu viel");
    expect(service("de").inputLabel()).toBe("Text mit Zeichenzähler");
    expect(service().inputLabel()).toBe("Text with character counter");
  });
});

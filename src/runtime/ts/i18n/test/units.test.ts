// SPDX-License-Identifier: MIT
import { afterEach, describe, expect, it } from "vitest";
import {
  buildLanguageChain,
  createCatalog,
  defineEntry,
  formatTemplate,
  formatValue,
  isPublicKey,
  languageFromLcid,
  normalizeLanguage,
  StaticLanguageProvider,
  translationKey,
  Translator,
  translate,
  translateIn,
  XrmLanguageProvider,
  type ITranslationDiagnostics,
} from "../src/index.ts";

const key = translationKey("a.b");

describe("translationKey", () => {
  it("accepts dotted keys", () => {
    expect(translationKey("a.b")).toBe("a.b");
    expect(translationKey("a")).toBe("a");
  });

  it.each(["", ".a", "a.", "a..b"])("rejects %j", (value) => {
    expect(() => translationKey(value)).toThrow(/non-empty, dot-separated segments/);
  });

  it("detects public keys", () => {
    expect(isPublicKey(translationKey("public.x"))).toBe(true);
    expect(isPublicKey(translationKey("publicx.y"))).toBe(false);
    expect(isPublicKey(translationKey("x.public.y"))).toBe(false);
  });
});

describe("language chain", () => {
  it("normalizes tags", () => {
    expect(normalizeLanguage("  De_AT ")).toBe("de-at");
    expect(normalizeLanguage("a_b_c")).toBe("a-b-c");
    expect(normalizeLanguage(null)).toBe("");
    expect(normalizeLanguage(undefined)).toBe("");
  });

  it("builds base languages and appends the fallback", () => {
    expect(buildLanguageChain("de-at", "en")).toEqual({
      languages: ["de-at", "de", "en"],
      ownCount: 2,
    });
    expect(buildLanguageChain("zh-hant-tw", "en").languages).toEqual([
      "zh-hant-tw",
      "zh-hant",
      "zh",
      "en",
    ]);
  });

  it("does not repeat the fallback", () => {
    expect(buildLanguageChain("en-gb", "en")).toEqual({ languages: ["en-gb", "en"], ownCount: 2 });
    expect(buildLanguageChain("en", "en")).toEqual({ languages: ["en"], ownCount: 1 });
  });

  it("keeps a leading hyphen tag terminating", () => {
    expect(buildLanguageChain("-x", "en")).toEqual({ languages: ["-x", "en"], ownCount: 1 });
  });
});

describe("formatValue", () => {
  it.each([
    [null, ""],
    [undefined, ""],
    ["text", "text"],
    [true, "true"],
    [false, "false"],
    [3, "3"],
    [-42, "-42"],
    [1234.5, "1234.5"],
    [0.1, "0.1"],
    [10n, "10"],
    [Number.NaN, "NaN"],
    [Number.POSITIVE_INFINITY, "Infinity"],
    [Number.NEGATIVE_INFINITY, "-Infinity"],
    [1e21, "1E+21"],
    [1.5e-7, "1.5E-07"],
    [1e-10, "1E-10"],
    [1e100, "1E+100"],
  ])("formats %s as %s", (value, expected) => {
    expect(formatValue(value)).toBe(expected);
  });
});

describe("formatTemplate", () => {
  it("does not treat inherited names as values", () => {
    expect(formatTemplate("{constructor}", {})).toBe("{constructor}");
  });

  it("keeps a placeholder with an empty name", () => {
    expect(formatTemplate("{}", { "": "x" })).toBe("{}");
  });

  it("treats undefined as an empty value", () => {
    expect(formatTemplate("[{a}]", { a: undefined })).toBe("[]");
  });

  it("handles a trailing brace", () => {
    expect(formatTemplate("a{", {})).toBe("a{");
    expect(formatTemplate("a}", {})).toBe("a}");
    expect(formatTemplate("{a", { a: "x" })).toBe("{a");
  });
});

describe("catalog", () => {
  it("looks up case-insensitively per language", () => {
    const catalog = createCatalog([defineEntry(key, { EN: "x", de_AT: "y" })]);

    expect(catalog.tryGetTemplate("en", key)).toBe("x");
    expect(catalog.tryGetTemplate("DE-at", key)).toBe("y");
    expect(catalog.tryGetTemplate("fr", key)).toBeUndefined();
    expect(catalog.tryGetTemplate("en", translationKey("other"))).toBeUndefined();
  });

  it("merges entries of one language", () => {
    const other = translationKey("c");
    const catalog = createCatalog([defineEntry(key, { en: "1" }), defineEntry(other, { en: "2" })]);

    expect(catalog.tryGetTemplate("en", key)).toBe("1");
    expect(catalog.tryGetTemplate("en", other)).toBe("2");
  });

  it("rejects duplicates", () => {
    expect(() =>
      createCatalog([defineEntry(key, { en: "1" }), defineEntry(key, { EN: "2" })]),
    ).toThrow(/Duplicate translation for a.b in en/);
  });
});

describe("Translator", () => {
  const catalog = createCatalog([defineEntry(key, { en: "E {n}", de: "D {n}" })]);

  function recorder(): { calls: unknown[][]; diagnostics: ITranslationDiagnostics } {
    const calls: unknown[][] = [];
    return {
      calls,
      diagnostics: { translationMissing: (...args) => calls.push(args) },
    };
  }

  it("uses the provider language and empty params by default", () => {
    const translator = new Translator(catalog, new StaticLanguageProvider("de"));

    expect(translator.translate(key, { n: 1 })).toBe("D 1");
    expect(translator.translate(key)).toBe("D {n}");
  });

  it("falls back to en when the provider has no language", () => {
    expect(new Translator(catalog, new StaticLanguageProvider()).translate(key)).toBe("E {n}");
  });

  it("reports nothing when the requested language has the key", () => {
    const { calls, diagnostics } = recorder();
    new Translator(catalog, new StaticLanguageProvider(), { diagnostics }).translateIn(
      "de-at",
      key,
    );

    expect(calls).toEqual([]);
  });

  it("reports a fallback language", () => {
    const { calls, diagnostics } = recorder();
    const translator = new Translator(catalog, new StaticLanguageProvider(), { diagnostics });

    expect(translator.translateIn("fr_CA", key)).toBe("E {n}");
    expect(calls).toEqual([[key, "fr-ca", "en"]]);
  });

  it("reports a missing key", () => {
    const { calls, diagnostics } = recorder();
    const translator = new Translator(catalog, new StaticLanguageProvider(), { diagnostics });
    const unknown = translationKey("x.y");

    expect(translator.translateIn("de", unknown)).toBe("x.y");
    expect(calls).toEqual([[unknown, "de", null]]);
  });

  it("works without diagnostics for fallbacks and misses", () => {
    const translator = new Translator(catalog, new StaticLanguageProvider());

    expect(translator.translateIn("fr", key)).toBe("E {n}");
    expect(translator.translateIn("fr", translationKey("zz"))).toBe("zz");
  });

  it("supports a custom fallback language", () => {
    const translator = new Translator(catalog, new StaticLanguageProvider(), {
      fallbackLanguage: " DE ",
    });

    expect(translator.translateIn(null, key)).toBe("D {n}");
    expect(translator.translateIn("  ", key)).toBe("D {n}");
  });

  it("rejects a blank fallback language", () => {
    expect(
      () => new Translator(catalog, new StaticLanguageProvider(), { fallbackLanguage: " " }),
    ).toThrow(/fallback language must not be blank/);
  });
});

describe("language providers", () => {
  const holder = globalThis as { Xrm?: unknown };

  afterEach(() => {
    delete holder.Xrm;
  });

  function setLanguageId(languageId: number | undefined): void {
    holder.Xrm = { Utility: { getGlobalContext: () => ({ userSettings: { languageId } }) } };
  }

  it("maps LCIDs", () => {
    expect(languageFromLcid(1033)).toBe("en");
    expect(languageFromLcid(1031)).toBe("de");
    expect(languageFromLcid(3079)).toBe("de-AT");
    expect(languageFromLcid(1)).toBeUndefined();
    expect(languageFromLcid(undefined)).toBeUndefined();
  });

  it("does not touch Xrm until asked", () => {
    let reads = 0;
    Object.defineProperty(holder, "Xrm", {
      configurable: true,
      get: () => {
        reads += 1;
        return undefined;
      },
    });
    const provider = new XrmLanguageProvider();

    expect(reads).toBe(0);
    expect(provider.getLanguage()).toBeUndefined();
    expect(reads).toBe(1);
  });

  it("reads the user language on every call", () => {
    const provider = new XrmLanguageProvider();
    setLanguageId(1031);
    expect(provider.getLanguage()).toBe("de");
    setLanguageId(1033);
    expect(provider.getLanguage()).toBe("en");
  });

  it("returns undefined for partial or unknown platform objects", () => {
    const provider = new XrmLanguageProvider();

    holder.Xrm = {};
    expect(provider.getLanguage()).toBeUndefined();
    holder.Xrm = { Utility: {} };
    expect(provider.getLanguage()).toBeUndefined();
    holder.Xrm = { Utility: { getGlobalContext: () => undefined } };
    expect(provider.getLanguage()).toBeUndefined();
    holder.Xrm = { Utility: { getGlobalContext: () => ({}) } };
    expect(provider.getLanguage()).toBeUndefined();
    setLanguageId(undefined);
    expect(provider.getLanguage()).toBeUndefined();
    setLanguageId(99999);
    expect(provider.getLanguage()).toBeUndefined();
  });

  it("returns the static language", () => {
    expect(new StaticLanguageProvider("fr").getLanguage()).toBe("fr");
    expect(new StaticLanguageProvider().getLanguage()).toBeUndefined();
  });
});

describe("typed translate", () => {
  const entry = defineEntry<{ readonly n: number }>(key, { en: "E {n}", de: "D {n}" });
  const plain = defineEntry(translationKey("a.c"), { en: "Plain", de: "Schlicht" });
  const translator = new Translator(
    createCatalog([entry, plain]),
    new StaticLanguageProvider("de"),
  );

  it("translates with checked parameters", () => {
    expect(translate(translator, entry, { n: 2 })).toBe("D 2");
    expect(translateIn(translator, "en", entry, { n: 3 })).toBe("E 3");
  });

  it("needs no parameters for a plain entry", () => {
    expect(translate(translator, plain)).toBe("Schlicht");
    expect(translateIn(translator, null, plain)).toBe("Plain");
  });

  it("rejects wrong parameters at compile time", () => {
    // @ts-expect-error -- "m" is not a placeholder of the entry.
    translate(translator, entry, { m: 1 });
    // @ts-expect-error -- the entry needs its parameters.
    translate(translator, entry);
    // @ts-expect-error -- a plain entry takes no parameters.
    translate(translator, plain, { n: 1 });
  });
});

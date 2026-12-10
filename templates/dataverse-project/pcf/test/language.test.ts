// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { PcfLanguageProvider } from "../CharacterCounter/language.ts";

describe("PcfLanguageProvider", () => {
  it("maps the LCID of the user and reads it on every call", () => {
    const settings = { languageId: 1031 };
    const provider = new PcfLanguageProvider(settings);
    expect(provider.getLanguage()).toBe("de");
    settings.languageId = 1033;
    expect(provider.getLanguage()).toBe("en");
  });

  it("has no language for an unknown LCID", () => {
    expect(new PcfLanguageProvider({ languageId: 9999 }).getLanguage()).toBeUndefined();
  });
});

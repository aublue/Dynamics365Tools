// SPDX-License-Identifier: MIT
import { afterAll, describe, expect, it } from "vitest";
import { DEFAULT_ENTRIES_GLOB, discoverForms } from "../src/index.ts";
import { createProject, removeProjects } from "./helpers.ts";

afterAll(removeProjects);

describe("discoverForms", () => {
  it("uses forms/**/*.entry.ts by default", () => {
    expect(DEFAULT_ENTRIES_GLOB).toBe("forms/**/*.entry.ts");
  });

  it("finds entry points and sorts them by web resource name", () => {
    const root = createProject({
      "forms/contact/Quick.entry.ts": "",
      "forms/account/Main.entry.ts": "",
      "forms/account/Main.script.ts": "",
      "other/Skipped.entry.ts": "",
    });

    const forms = discoverForms(root, "acme", DEFAULT_ENTRIES_GLOB);

    expect(forms.map((form) => form.webResourceName)).toEqual([
      "acme_/forms/account/Main.js",
      "acme_/forms/contact/Quick.js",
    ]);
  });

  it("honors a custom glob", () => {
    const root = createProject({ "ui/account/Main.entry.ts": "", "forms/account/X.entry.ts": "" });

    const forms = discoverForms(root, "acme", "ui/**/*.entry.ts");

    expect(forms.map((form) => form.entryFile)).toEqual(["ui/account/Main.entry.ts"]);
  });

  it("returns nothing when there are no entry points", () => {
    expect(discoverForms(createProject({}), "acme", DEFAULT_ENTRIES_GLOB)).toEqual([]);
  });

  it("rejects two entry points that produce the same web resource", () => {
    const root = createProject({
      "forms/account/Main.entry.ts": "",
      "forms/account/old/account/Main.entry.ts": "",
    });

    expect(() => discoverForms(root, "acme", DEFAULT_ENTRIES_GLOB)).toThrow(
      /both produce the web resource "acme_\/forms\/account\/Main.js"/,
    );
  });
});

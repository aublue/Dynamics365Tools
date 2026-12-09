// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { moduleResources, scriptFiles } from "../src/form-assets.ts";
import { assertPublisherPrefix, describeForm } from "../src/naming.ts";

describe("describeForm", () => {
  it("derives all names from the entry file and the prefix", () => {
    expect(describeForm("forms/account/AccountMainForm.entry.ts", "acme")).toEqual({
      entryFile: "forms/account/AccountMainForm.entry.ts",
      entity: "account",
      formName: "AccountMainForm",
      webResourceName: "acme_/forms/account/AccountMainForm.js",
      entryName: "acme_/forms/account/AccountMainForm",
      namespace: ["acme", "forms", "account", "AccountMainForm"],
      functionName: "acme.forms.account.AccountMainForm.onLoad",
    });
  });

  it("accepts Windows separators and nested folders (the closest folder is the table)", () => {
    const form = describeForm("forms\\sales\\new_project\\Main_2.entry.ts", "ab1");
    expect(form.entryFile).toBe("forms/sales/new_project/Main_2.entry.ts");
    expect(form.entity).toBe("new_project");
  });

  it.each(["forms/account/Main.ts", "forms/account/Main.entry.js", "forms/account/.entry.ts"])(
    "rejects the file %s",
    (file) => {
      expect(() => describeForm(file, "acme")).toThrow(/Invalid entry point/);
    },
  );

  it.each(["forms/account/Main-Form.entry.ts", "forms/account/1Main.entry.ts"])(
    "rejects the form name in %s",
    (file) => {
      expect(() => describeForm(file, "acme")).toThrow(/Invalid entry point/);
    },
  );

  it.each([
    "forms/Account/Main.entry.ts",
    "forms/1x/Main.entry.ts",
    "forms/my-table/Main.entry.ts",
  ])("rejects the table folder of %s", (file) => {
    expect(() => describeForm(file, "acme")).toThrow(/Invalid table folder/);
  });
});

describe("assertPublisherPrefix", () => {
  it.each(["ab", "acme", "abcdefgh", "a1"])("accepts %s", (prefix) => {
    expect(() => {
      assertPublisherPrefix(prefix);
    }).not.toThrow();
  });

  it.each(["a", "abcdefghi", "Acme", "1ab", "a_b", "", "ac me", "acme-"])(
    "rejects %s",
    (prefix) => {
      expect(() => {
        assertPublisherPrefix(prefix);
      }).toThrow(/Invalid publisher prefix/);
    },
  );
});

describe("scriptFiles", () => {
  it("keeps only script files, relative, unique and sorted", () => {
    const resources = [
      "/p/forms/account/B.script.ts",
      "/p/forms/account/A.script.ts",
      "/p/forms/account/B.script.ts",
      "/p/forms/account/AccountMainForm.entry.ts",
      "/p/services/Policy.ts",
    ];
    expect(scriptFiles(resources, "/p")).toEqual([
      "forms/account/A.script.ts",
      "forms/account/B.script.ts",
    ]);
  });
});

describe("moduleResources", () => {
  it("reads the resource without query and merged modules", () => {
    const merged = { resource: "/p/a.ts?x=1", modules: [{ resource: "/p/b.ts" }, {}] };
    expect(moduleResources(merged)).toEqual(["/p/a.ts", "/p/b.ts"]);
  });

  it("ignores modules without a file", () => {
    expect(moduleResources({ resource: 5 })).toEqual([]);
  });
});

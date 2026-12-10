// SPDX-License-Identifier: MIT
import { describe, expect, it, vi } from "vitest";
import {
  FakeFormatting,
  FakeNavigation,
  FakeResources,
  FakeUtils,
  PcfFakeError,
  parseResx,
} from "../src/index.ts";

describe("parseResx", () => {
  const resx = `<?xml version="1.0"?>
<root>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <data name="Greeting" xml:space="preserve">
    <value>Hello &amp; &lt;welcome&gt; &quot;you&quot; &apos;all&apos;</value>
    <comment>ignored</comment>
  </data>
  <data name="Multi"><value>line1
line2</value></data>
  <data name="Logo" type="System.Resources.ResXFileRef, System.Windows.Forms"><value>logo.png;System.Byte[]</value></data>
  <data name="Blob" mimetype="application/x-microsoft.net.object.binary.base64"><value>AAAA</value></data>
  <data name="A&amp;B"><value>&amp;lt;</value></data>
</root>`;

  it("reads string entries and decodes the XML entities", () => {
    expect(parseResx(resx)).toEqual({
      Greeting: "Hello & <welcome> \"you\" 'all'",
      Multi: "line1\nline2",
      "A&B": "&lt;",
    });
  });

  it("returns an empty map for text without entries", () => {
    expect(parseResx("<root/>")).toEqual({});
  });
});

describe("FakeResources", () => {
  it("returns strings and throws for an unknown id", () => {
    const resources = new FakeResources({ a: "A", constructor: "own" });
    expect(resources.getString("a")).toBe("A");
    expect(resources.getString("constructor")).toBe("own");
    expect(() => resources.getString("b")).toThrow(
      new PcfFakeError("Resource string 'b' is not defined."),
    );
    expect(() => new FakeResources().getString("toString")).toThrow(PcfFakeError);
  });

  it("serves files to the success callback or reports failure", () => {
    const resources = new FakeResources({}, { logo: "data" });
    const success = vi.fn();
    const failure = vi.fn();
    resources.getResource("logo", success, failure);
    expect(success).toHaveBeenCalledExactlyOnceWith("data");
    expect(failure).not.toHaveBeenCalled();
    resources.getResource("none", success, failure);
    expect(success).toHaveBeenCalledOnce();
    expect(failure).toHaveBeenCalledOnce();
  });

  it("does not take the strings as files", () => {
    const failure = vi.fn();
    new FakeResources({ a: "A" }).getResource("a", vi.fn(), failure);
    expect(failure).toHaveBeenCalledOnce();
  });
});

describe("FakeFormatting", () => {
  const formatting = new FakeFormatting();
  const date = new Date("2026-03-05T23:30:00Z");

  it("formats numbers", () => {
    expect(formatting.formatInteger(1234567.89)).toBe("1,234,568");
    expect(formatting.formatDecimal(1234.5)).toBe("1,234.50");
    expect(formatting.formatDecimal(1234.5, 0)).toBe("1,235");
    expect(formatting.formatDecimal(1.23456, 3)).toBe("1.235");
    expect(formatting.formatCurrency(1234.5)).toBe("$1,234.50");
    expect(formatting.formatCurrency(-5, 0, "EUR ")).toBe("-EUR 5");
    expect(formatting.formatCurrency(0)).toBe("$0.00");
  });

  it("formats dates in UTC", () => {
    expect(formatting.formatDateShort(date)).toBe("3/5/26");
    expect(formatting.formatDateShort(date, true)).toBe("3/5/26, 11:30 PM");
    expect(formatting.formatDateShort(date, false)).toBe("3/5/26");
    expect(formatting.formatDateLong(date)).toBe("March 5, 2026");
    expect(formatting.formatDateYearMonth(date)).toBe("March 2026");
  });

  it("uses the locale of the constructor", () => {
    const german = new FakeFormatting("de-DE");
    expect(german.formatDecimal(1234.5)).toBe("1.234,50");
    expect(german.formatDateLong(date)).toBe("5. März 2026");
  });

  it("throws for members outside the subset", () => {
    const members: [() => unknown, string][] = [
      [() => formatting.formatDateAsFilterStringInUTC(), "formatDateAsFilterStringInUTC"],
      [() => formatting.formatDateLongAbbreviated(), "formatDateLongAbbreviated"],
      [() => formatting.formatLanguage(), "formatLanguage"],
      [() => formatting.formatTime(), "formatTime"],
      [() => formatting.getWeekOfYear(), "getWeekOfYear"],
    ];
    for (const [call, name] of members) {
      expect(call).toThrow(
        new PcfFakeError(`formatting.${name} is not supported by the PCF fake.`),
      );
    }
  });
});

describe("FakeUtils", () => {
  it("matches privileges exactly and records the checks", () => {
    const utils = new FakeUtils();
    expect(utils.grantPrivilege("account", 1, 3)).toBe(utils);
    expect(utils.hasEntityPrivilege("account", 1, 3)).toBe(true);
    expect(utils.hasEntityPrivilege("account", 1, 2)).toBe(false);
    expect(utils.hasEntityPrivilege("account", 2, 3)).toBe(false);
    expect(utils.hasEntityPrivilege("contact", 1, 3)).toBe(false);
    expect(utils.calls[0]).toEqual({ method: "hasEntityPrivilege", args: ["account", 1, 3] });
    expect(utils.calls).toHaveLength(4);
  });

  it("does not mix up entities whose names run into the privilege numbers", () => {
    const utils = new FakeUtils().grantPrivilege("a", 1, 1);
    expect(utils.hasEntityPrivilege("a|1", 1, 1)).toBe(false);
  });

  it("returns scripted metadata and rejects for unknown tables", async () => {
    const utils = new FakeUtils();
    expect(utils.setEntityMetadata("account", { LogicalName: "account" })).toBe(utils);
    await expect(utils.getEntityMetadata("account", ["name"])).resolves.toEqual({
      LogicalName: "account",
    });
    await expect(utils.getEntityMetadata("contact")).rejects.toThrow(
      new PcfFakeError("No metadata is set for table 'contact'."),
    );
    expect(utils.calls).toEqual([
      { method: "getEntityMetadata", args: ["account", ["name"]] },
      { method: "getEntityMetadata", args: ["contact", undefined] },
    ]);
  });

  it("answers lookup dialogs in order and rejects when no answer is left", async () => {
    const utils = new FakeUtils();
    const first = [{ id: "1", entityType: "account" }];
    const second = [{ id: "2", entityType: "contact" }];
    expect(utils.answerLookups(first, second)).toBe(utils);
    const options = { entityTypes: ["account"] };
    await expect(utils.lookupObjects(options)).resolves.toBe(first);
    await expect(utils.lookupObjects(options)).resolves.toBe(second);
    await expect(utils.lookupObjects(options)).rejects.toThrow(
      new PcfFakeError(
        "A lookup dialog was opened without a scripted answer; call answerLookups first.",
      ),
    );
    expect(utils.calls).toHaveLength(3);
    expect(utils.calls[0]).toEqual({ method: "lookupObjects", args: [options] });
  });
});

describe("FakeNavigation", () => {
  it("records calls without trailing undefined arguments", async () => {
    const navigation = new FakeNavigation();
    await navigation.openAlertDialog({ text: "Hi" });
    await navigation.openErrorDialog({ message: "m" });
    await navigation.openFile(
      { fileContent: "", fileName: "f", fileSize: 0, mimeType: "t" },
      {
        openMode: 1,
      },
    );
    navigation.openUrl("https://example.test");
    navigation.openUrl("https://example.test", { width: 1 });
    navigation.openWebResource("wr", undefined, "data");
    expect(navigation.calls.map((call) => call.method)).toEqual([
      "openAlertDialog",
      "openErrorDialog",
      "openFile",
      "openUrl",
      "openUrl",
      "openWebResource",
    ]);
    expect(navigation.callsOf("openAlertDialog")).toEqual([[{ text: "Hi" }]]);
    expect(navigation.callsOf("openUrl")).toEqual([
      ["https://example.test"],
      ["https://example.test", { width: 1 }],
    ]);
    expect(navigation.callsOf("openWebResource")).toEqual([["wr", undefined, "data"]]);
    expect(navigation.callsOf("openForm")).toEqual([]);
  });

  it("opens forms with an empty result", async () => {
    const navigation = new FakeNavigation();
    await expect(navigation.openForm({ entityName: "account" }, { a: "b" })).resolves.toEqual({
      savedEntityReference: [],
    });
    expect(navigation.callsOf("openForm")).toEqual([[{ entityName: "account" }, { a: "b" }]]);
  });

  it("answers confirm dialogs from the script and rejects without one", async () => {
    const navigation = new FakeNavigation();
    expect(navigation.answerConfirmDialogs(true, false)).toBe(navigation);
    await expect(navigation.openConfirmDialog({ text: "Sure?" })).resolves.toEqual({
      confirmed: true,
    });
    await expect(navigation.openConfirmDialog({ text: "Sure?" })).resolves.toEqual({
      confirmed: false,
    });
    await expect(navigation.openConfirmDialog({ text: "Delete?" }, { width: 1 })).rejects.toThrow(
      new PcfFakeError(
        "A confirm dialog ('Delete?') was opened without a scripted answer; call answerConfirmDialogs first.",
      ),
    );
    expect(navigation.calls).toHaveLength(3);
    expect(navigation.callsOf("openConfirmDialog")).toEqual([
      [{ text: "Sure?" }],
      [{ text: "Sure?" }],
      [{ text: "Delete?" }, { width: 1 }],
    ]);
  });

  it("hands out a copy of the call log", () => {
    const navigation = new FakeNavigation();
    navigation.openUrl("u");
    (navigation.calls as unknown[]).length = 0;
    expect(navigation.calls).toHaveLength(1);
  });
});

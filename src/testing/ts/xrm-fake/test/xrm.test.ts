// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import {
  FakeNavigation,
  XrmFakeError,
  createGlobalContext,
  createXrm,
  installXrm,
} from "../src/index.ts";
import { accountForm } from "./fixtures.ts";

describe("Xrm.Navigation", () => {
  it("records alert, error, form and page navigation calls", async () => {
    const navigation = new FakeNavigation();

    await navigation.openAlertDialog({ text: "Done" });
    await navigation.openErrorDialog({ message: "Failed" });
    const formResult = await navigation.openForm({ entityName: "contact" }, { name: "x" });
    await navigation.navigateTo({ pageType: "entitylist", entityName: "account" }, { target: 1 });
    navigation.openUrl("https://example.com", { width: 10, height: 10 });
    navigation.openFile({
      fileContent: "",
      fileName: "a.txt",
      fileSize: 0,
      mimeType: "text/plain",
    });
    navigation.openWebResource("new_page.html", undefined, "data");

    expect(formResult).toEqual({ savedEntityReference: [] });
    expect(navigation.calls.map((call) => call.method)).toEqual([
      "openAlertDialog",
      "openErrorDialog",
      "openForm",
      "navigateTo",
      "openUrl",
      "openFile",
      "openWebResource",
    ]);
    expect(navigation.callsOf("openAlertDialog")).toEqual([[{ text: "Done" }]]);
    expect(navigation.callsOf("openForm")).toEqual([[{ entityName: "contact" }, { name: "x" }]]);
    expect(navigation.callsOf("openWebResource")).toEqual([["new_page.html", undefined, "data"]]);
  });

  it("drops only trailing arguments that were not passed", () => {
    const navigation = new FakeNavigation();

    navigation.openUrl("https://example.com");
    navigation.openWebResource("page.html");
    navigation.openWebResource("page.html", undefined, "data");
    navigation.openWebResource("page.html", { openInNewWindow: true, height: 1, width: 2 });
    (navigation.openUrl as (url?: string) => void)();

    expect(navigation.calls.map((call) => call.args)).toStrictEqual([
      ["https://example.com"],
      ["page.html"],
      ["page.html", undefined, "data"],
      ["page.html", { openInNewWindow: true, height: 1, width: 2 }],
      [],
    ]);
  });

  it("answers confirm dialogs with scripted answers", async () => {
    const navigation = new FakeNavigation();
    navigation.answerConfirmDialogs(true, false);

    const first = await navigation.openConfirmDialog({ text: "Delete?" });
    const second = await navigation.openConfirmDialog({ text: "Really?" }, { width: 1, height: 1 });

    expect([first.confirmed, second.confirmed]).toEqual([true, false]);
    expect(navigation.callsOf("openConfirmDialog")).toEqual([
      [{ text: "Delete?" }],
      [{ text: "Really?" }, { width: 1, height: 1 }],
    ]);
  });

  it("rejects a confirm dialog without a scripted answer", async () => {
    const navigation = new FakeNavigation();

    await expect(navigation.openConfirmDialog({ text: "Delete?" })).rejects.toThrow(
      "A confirm dialog ('Delete?') was opened without a scripted answer",
    );
  });
});

describe("Xrm.Utility", () => {
  it("tracks the progress indicator", () => {
    const xrm = createXrm();

    expect(xrm.Utility.progressIndicator).toBeNull();
    xrm.Utility.showProgressIndicator("Working");
    expect(xrm.Utility.progressIndicator).toBe("Working");
    xrm.Utility.closeProgressIndicator();

    expect(xrm.Utility.progressIndicator).toBeNull();
    expect(xrm.Utility.calls).toEqual([
      { method: "showProgressIndicator", args: ["Working"] },
      { method: "closeProgressIndicator", args: [] },
    ]);
  });

  it("returns the global context with the configured user language", () => {
    const xrm = createXrm({ userSettings: { languageId: 1031 } });

    expect(xrm.Utility.getGlobalContext().userSettings.languageId).toBe(1031);
  });

  it("shares the global context of a fake form", () => {
    const form = accountForm({ userSettings: { languageId: 1036 } });
    const xrm = createXrm({ formContext: form });

    expect(xrm.Utility.getGlobalContext()).toBe(form.globalContext);
    expect(xrm.Utility.getGlobalContext().userSettings.languageId).toBe(1036);
  });

  it("throws for members it does not support", () => {
    const xrm = createXrm();

    expect(() => xrm.Utility.getResourceString("res", "key")).toThrow(
      "Xrm.Utility.getResourceString is not supported by @d365tools/xrm-fake.",
    );
  });
});

describe("createXrm", () => {
  it("provides Web API, navigation and utility fakes", () => {
    const xrm = createXrm();

    expect(xrm.WebApi.callCount("createRecord")).toBe(0);
    expect(xrm.Navigation.calls).toEqual([]);
  });

  it("throws for the panel, device, encoding and app APIs", () => {
    const xrm = createXrm();

    expect(() => {
      xrm.Panel.loadPanel("u", "t");
    }).toThrow("Xrm.Panel.loadPanel is not supported");
    expect(() => xrm.Encoding.xmlEncode("x")).toThrow(XrmFakeError);
    expect(() => xrm.Device.getBarcodeValue()).toThrow(XrmFakeError);
    expect(() => xrm.App.clearGlobalNotification("id")).toThrow(XrmFakeError);
  });

  it("does not look like a promise", () => {
    expect((createXrm() as unknown as { then?: unknown }).then).toBeUndefined();
  });
});

describe("installXrm", () => {
  it("publishes the fake as global Xrm and removes it again", () => {
    const installation = installXrm();

    expect((globalThis as unknown as { Xrm: unknown }).Xrm).toBe(installation.xrm);
    installation.uninstall();
    expect("Xrm" in globalThis).toBe(false);
  });

  it("restores a previous value on a custom target", () => {
    const original = { name: "original" };
    const target: Record<string, unknown> = { Xrm: original };
    const xrm = createXrm();

    const installation = installXrm(target, xrm);
    expect(target["Xrm"]).toBe(xrm);
    installation.uninstall();

    expect(target["Xrm"]).toBe(original);
  });
});

describe("global context", () => {
  it("uses English, a web client and defaults for the user", async () => {
    const context = createGlobalContext();

    expect(context.userSettings.languageId).toBe(1033);
    expect(context.userSettings.userId).toBe("{00000000-0000-0000-0000-000000000001}");
    expect(context.userSettings.userName).toBe("Test User");
    expect(context.userSettings.isRTL).toBe(false);
    expect(context.userSettings.roles.getLength()).toBe(0);
    expect(context.userSettings.getTimeZoneOffsetMinutes()).toBe(0);
    expect(context.userSettings.transactionCurrency.entityType).toBe("transactioncurrency");
    expect(context.client.getClient()).toBe("Web");
    expect(context.client.getClientState()).toBe("Online");
    expect(context.client.isOffline()).toBe(false);
    expect(context.client.isNetworkAvailable()).toBe(true);
    expect(context.organizationSettings.languageId).toBe(1033);
    expect(context.organizationSettings.isAutoSaveEnabled).toBe(true);
    expect(context.organizationSettings.uniqueName).toBe("org");
    expect(context.getClientUrl()).toBe("https://org.example.com");
    expect(context.getCurrentAppUrl()).toBe("https://org.example.com");
    expect(await context.getCurrentAppName()).toBe("Test App");
    expect(context.getVersion()).toBe("9.2.0.0");
    expect(context.isOnPremise()).toBe(false);
    expect(context.getTimeZoneOffsetMinutes()).toBe(0);
    expect(context.getCurrentTheme()).toBe("default");
    expect(context.getWebResourceUrl("new_/a.js")).toBe(
      "https://org.example.com/WebResources/new_/a.js",
    );
    expect(context.prependOrgName("/x")).toBe("/x");
  });

  it("applies the configured values", async () => {
    const role = { id: "r1", entityType: "role", name: "Sales" };
    const currency = { id: "c1", entityType: "transactioncurrency", name: "Euro" };
    const context = createGlobalContext({
      userSettings: {
        languageId: 1031,
        userId: "AAAAAAAA-0000-0000-0000-000000000009",
        userName: "Anna",
        roles: [role],
        timeZoneOffsetMinutes: 60,
        isRTL: true,
        transactionCurrency: currency,
      },
      organizationLanguageId: 1031,
      clientUrl: "https://contoso.example.com",
      appName: "Sales Hub",
      isAutoSaveEnabled: false,
    });

    expect(context.userSettings.userId).toBe("{AAAAAAAA-0000-0000-0000-000000000009}");
    expect(context.userSettings.userName).toBe("Anna");
    expect(context.userSettings.roles.get("r1")).toEqual(role);
    expect(context.userSettings.transactionCurrency).toEqual(currency);
    expect(context.userSettings.isRTL).toBe(true);
    expect(context.getTimeZoneOffsetMinutes()).toBe(60);
    expect(context.organizationSettings.languageId).toBe(1031);
    expect(context.organizationSettings.isAutoSaveEnabled).toBe(false);
    expect(context.getClientUrl()).toBe("https://contoso.example.com");
    expect(await context.getCurrentAppName()).toBe("Sales Hub");
  });

  it("throws for members without an offline value", () => {
    const context = createGlobalContext();

    expect(() => context.getCurrentAppSetting("x")).toThrow(
      "globalContext.getCurrentAppSetting is not supported",
    );
    expect(() => context.client.getFormFactor()).toThrow(XrmFakeError);
  });
});

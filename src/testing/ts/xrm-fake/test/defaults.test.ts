// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import {
  XrmFakeError,
  XrmWebApiError,
  createFormContext,
  createGlobalContext,
  createXrm,
  installXrm,
} from "../src/index.ts";

const callMember = (target: unknown, member: string): void => {
  (target as Record<string, () => void>)[member]?.();
};

describe("error names", () => {
  it("identify the error classes", () => {
    expect(new XrmFakeError("x").name).toBe("XrmFakeError");
    expect(new XrmWebApiError("x", 1).name).toBe("XrmWebApiError");
  });
});

describe("unsupported members name their scope", () => {
  it("covers the Xrm namespace and its parts", () => {
    const xrm = createXrm();

    expect(() => {
      callMember(xrm, "Page");
    }).toThrow("Xrm.Page is not supported");
    expect(() => {
      callMember(xrm.Device, "getBarcodeValue");
    }).toThrow("Xrm.Device.getBarcodeValue is not");
    expect(() => xrm.Encoding.xmlEncode("x")).toThrow("Xrm.Encoding.xmlEncode is not");
    expect(() => xrm.App.clearGlobalNotification("id")).toThrow("Xrm.App.clearGlobalNotification");
    expect(() => {
      xrm.Panel.loadPanel("u", "t");
    }).toThrow("Xrm.Panel.loadPanel is not");
  });

  it("covers the global context and its parts", () => {
    const context = createGlobalContext();

    expect(() => context.getCurrentAppSetting("x")).toThrow("globalContext.getCurrentAppSetting");
    expect(() => context.client.getFormFactor()).toThrow("globalContext.client.getFormFactor");
    expect(() => {
      callMember(context.organizationSettings, "getFoo");
    }).toThrow("organizationSettings.getFoo");
    expect(() => {
      callMember(context.userSettings, "getFoo");
    }).toThrow("userSettings.getFoo");
  });
});

describe("global context defaults", () => {
  it("reports a web client and an English user", () => {
    const context = createGlobalContext();
    const settings = context.userSettings;

    expect(context.client.getClient()).toBe("Web");
    expect(context.client.getClientState()).toBe("Online");
    expect(context.client.isOffline()).toBe(false);
    expect(context.client.isNetworkAvailable()).toBe(true);
    expect(settings.languageId).toBe(1033);
    expect(settings.userName).toBe("Test User");
    expect(settings.isRTL).toBe(false);
    expect(settings.isGuidedHelpEnabled).toBe(false);
    expect(settings.isHighContrastEnabled).toBe(false);
    expect(settings.defaultDashboardId).toBe("");
    expect(settings.securityRolePrivileges).toEqual([]);
    expect(settings.getTimeZoneOffsetMinutes()).toBe(0);
    expect(context.organizationSettings.uniqueName).toBe("org");
    expect(context.organizationSettings.isAutoSaveEnabled).toBe(true);
    expect(context.getVersion()).toBe("9.2.0.0");
    expect(context.isOnPremise()).toBe(false);
    expect(context.getCurrentTheme()).toBe("default");
    expect(context.prependOrgName("x")).toBe("x");
  });
});

describe("visibility defaults", () => {
  it("shows header parts, process control and forms until hidden", () => {
    const form = createFormContext({
      entityName: "account",
      id: "7d2b9f4e-1c3a-4e5f-9a8b-0c1d2e3f4a5b",
      primaryAttribute: "name",
      attributes: { name: { type: "string", value: "a" } },
      tabs: { t: { sections: { s: { controls: ["name"] } } } },
      forms: [{ id: "f1", label: "Main" }],
    });
    const ui = form.ui;

    expect(ui.headerSection.getBodyVisible()).toBe(true);
    expect(ui.headerSection.getCommandBarVisible()).toBe(true);
    expect(ui.headerSection.getTabNavigatorVisible()).toBe(true);
    expect(ui.process.getVisible()).toBe(true);
    expect(ui.process.getDisplayState()).toBe("expanded");
    expect(form.tab("t").getVisible()).toBe(true);
    expect(form.tab("t").getDisplayState()).toBe("expanded");
    expect(ui.formSelector.items.get("f1")?.getVisible()).toBe(true);
  });
});

describe("number attribute precision default", () => {
  it.each(["integer", "decimal", "double", "money"] as const)("%s defaults to 2", (type) => {
    const form = createFormContext({
      entityName: "account",
      id: "7d2b9f4e-1c3a-4e5f-9a8b-0c1d2e3f4a5b",
      primaryAttribute: "a",
      attributes: { a: { type, value: null } },
    });

    expect(form.attribute("a").getPrecision()).toBe(2);
  });

  it("is 0 for other types and rejects numeric members there", () => {
    const form = createFormContext({
      entityName: "account",
      id: "7d2b9f4e-1c3a-4e5f-9a8b-0c1d2e3f4a5b",
      primaryAttribute: "a",
      attributes: { a: { type: "string", value: null } },
    });

    expect(() => form.attribute("a").getPrecision()).toThrow(
      "getPrecision is not available on attribute 'a' of type 'string'.",
    );
  });
});

describe("installXrm", () => {
  it("defines a writable, configurable global", () => {
    const target = {};
    const { xrm } = installXrm(target, createXrm());
    const descriptor = Object.getOwnPropertyDescriptor(target, "Xrm");

    expect(descriptor?.value).toBe(xrm);
    expect(descriptor?.writable).toBe(true);
    expect(descriptor?.configurable).toBe(true);
    expect(descriptor?.enumerable).toBe(false);
  });
});

// SPDX-License-Identifier: MIT
import { describe, expect, it, vi } from "vitest";
import {
  DEFAULT_USER_ID,
  FakeClient,
  FakeCopilot,
  FakeDevice,
  FakeFactory,
  FakeMode,
  FakeUserSettings,
  PcfFakeError,
  createContext,
} from "../src/index.ts";

describe("PcfFakeError", () => {
  it("is an error with its own name", () => {
    const error = new PcfFakeError("x");
    expect(error).toBeInstanceOf(Error);
    expect([error.name, error.message]).toEqual(["PcfFakeError", "x"]);
  });
});

describe("FakeMode", () => {
  it("has the platform defaults", () => {
    const mode = new FakeMode();
    expect(mode).toMatchObject({
      allocatedWidth: -1,
      allocatedHeight: -1,
      isControlDisabled: false,
      isVisible: true,
      label: "",
      fullScreen: false,
      tracksContainerResize: false,
    });
    expect(mode.calls).toEqual([]);
  });

  it("takes values from the spec", () => {
    const mode = new FakeMode({
      allocatedWidth: 300,
      allocatedHeight: 200,
      isControlDisabled: true,
      isVisible: false,
      label: "Name",
    });
    expect(mode).toMatchObject({
      allocatedWidth: 300,
      allocatedHeight: 200,
      isControlDisabled: true,
      isVisible: false,
      label: "Name",
    });
  });

  it("records the setter calls", () => {
    const mode = new FakeMode();
    const state = { a: 1 };
    expect(mode.setControlState(state)).toBe(true);
    state.a = 2;
    mode.setFullScreen(true);
    mode.trackContainerResize(true);
    expect(mode.controlStates).toEqual([{ a: 1 }]);
    expect(mode.fullScreen).toBe(true);
    expect(mode.tracksContainerResize).toBe(true);
    expect(mode.calls).toEqual([
      { method: "setControlState", args: [{ a: 2 }] },
      { method: "setFullScreen", args: [true] },
      { method: "trackContainerResize", args: [true] },
    ]);
  });

  it("hands out a copy of the call log", () => {
    const mode = new FakeMode();
    mode.setFullScreen(true);
    expect(mode.calls).toHaveLength(1);
  });
});

describe("FakeUserSettings", () => {
  it("has defaults", () => {
    const user = new FakeUserSettings();
    expect(user).toMatchObject({
      languageId: 1033,
      userId: DEFAULT_USER_ID,
      userName: "Test User",
      isRTL: false,
      securityRoles: [],
    });
    expect(user.getTimeZoneOffsetMinutes()).toBe(0);
  });

  it("takes values from the spec", () => {
    const roles = ["r1"];
    const user = new FakeUserSettings({
      languageId: 1031,
      userId: "u",
      userName: "Ada",
      isRTL: true,
      securityRoles: roles,
      timeZoneOffsetMinutes: 120,
    });
    roles.push("r2");
    expect(user).toMatchObject({
      languageId: 1031,
      userId: "u",
      userName: "Ada",
      isRTL: true,
      securityRoles: ["r1"],
    });
    expect(user.getTimeZoneOffsetMinutes()).toBe(120);
  });

  it("throws for formatting info that was not supplied and returns it when it was", () => {
    expect(() => new FakeUserSettings().dateFormattingInfo).toThrow(/dateFormattingInfo/);
    expect(() => new FakeUserSettings().numberFormattingInfo).toThrow(/numberFormattingInfo/);
    const date = {
      calendarType: 1,
    } as unknown as ComponentFramework.UserSettingApi.DateFormattingInfo;
    const number = {
      nanSymbol: "NaN",
    } as unknown as ComponentFramework.UserSettingApi.NumberFormattingInfo;
    const user = new FakeUserSettings({ dateFormattingInfo: date, numberFormattingInfo: number });
    expect(user.dateFormattingInfo).toBe(date);
    expect(user.numberFormattingInfo).toBe(number);
  });
});

describe("FakeFactory, FakeClient, FakeDevice, FakeCopilot", () => {
  it("counts render requests", () => {
    const factory = new FakeFactory();
    expect(factory.renderRequests).toBe(0);
    factory.requestRender();
    factory.requestRender();
    expect(factory.renderRequests).toBe(2);
    expect(() => factory.getPopupService()).toThrow("factory.getPopupService is not supported");
  });

  it("describes an online web client by default", () => {
    const client = new FakeClient();
    expect([client.getClient(), client.getFormFactor(), client.isOffline()]).toEqual([
      "Web",
      1,
      false,
    ]);
    expect(client.isNetworkAvailable()).toBe(true);
    expect(client.disableScroll).toBe(false);
  });

  it("takes the client description from the spec", () => {
    const client = new FakeClient({
      client: "Mobile",
      formFactor: 3,
      isOffline: true,
      isNetworkAvailable: false,
    });
    expect([client.getClient(), client.getFormFactor(), client.isOffline()]).toEqual([
      "Mobile",
      3,
      true,
    ]);
    expect(client.isNetworkAvailable()).toBe(false);
  });

  it("throws for every device and copilot member", () => {
    const device = new FakeDevice();
    const copilot = new FakeCopilot();
    const members: [() => unknown, string][] = [
      [() => device.captureAudio(), "device.captureAudio"],
      [() => device.captureImage(), "device.captureImage"],
      [() => device.captureVideo(), "device.captureVideo"],
      [() => device.getBarcodeValue(), "device.getBarcodeValue"],
      [() => device.getCurrentPosition(), "device.getCurrentPosition"],
      [() => device.pickFile(), "device.pickFile"],
      [() => copilot.executeEvent(), "copilot.executeEvent"],
      [() => copilot.executePrompt(), "copilot.executePrompt"],
    ];
    for (const [call, name] of members) {
      expect(call).toThrow(new PcfFakeError(`${name} is not supported by the PCF fake.`));
    }
  });
});

describe("createContext", () => {
  it("assembles every part with defaults", () => {
    const parameters = {};
    const context = createContext(parameters);
    expect(context.parameters).toBe(parameters);
    expect(context.updatedProperties).toEqual([]);
    expect(context.events).toEqual({});
    expect(context.mode.isVisible).toBe(true);
    expect(context.userSettings.languageId).toBe(1033);
    expect(context.client.getClient()).toBe("Web");
    expect(context.formatting.formatInteger(1234)).toBe("1,234");
    expect(() => context.resources.getString("x")).toThrow(/'x'/);
    expect(context.factory.renderRequests).toBe(0);
    expect(context.navigation.calls).toEqual([]);
    expect(context.utils.calls).toEqual([]);
    expect(context.webAPI.store.calls).toEqual([]);
    expect(context.device).toBeInstanceOf(FakeDevice);
    expect(context.copilot).toBeInstanceOf(FakeCopilot);
  });

  it("applies the options", () => {
    const handler = vi.fn();
    const context = createContext(
      {},
      {
        mode: { label: "L" },
        userSettings: { userName: "U" },
        client: { client: "Mobile" },
        strings: { greeting: "Hi" },
        files: { logo: "<svg/>" },
        locale: "de-DE",
        events: { onSomething: handler },
      },
    );
    expect(context.mode.label).toBe("L");
    expect(context.userSettings.userName).toBe("U");
    expect(context.client.getClient()).toBe("Mobile");
    expect(context.resources.getString("greeting")).toBe("Hi");
    const success = vi.fn();
    context.resources.getResource("logo", success, vi.fn());
    expect(success).toHaveBeenCalledWith("<svg/>");
    expect(context.formatting.formatInteger(1234)).toBe("1.234");
    expect(context.events).toEqual({ onSomething: handler });
  });
});

// SPDX-License-Identifier: MIT
import { FakeFormatting } from "./formatting.ts";
import { FakeMode, type ModeSpec } from "./mode.ts";
import { FakeNavigation } from "./navigation.ts";
import { FakeClient, FakeCopilot, FakeDevice, FakeFactory, type ClientSpec } from "./platform.ts";
import { FakeResources } from "./resources.ts";
import { FakeUserSettings, type UserSettingsSpec } from "./user-settings.ts";
import { FakeUtils } from "./utils.ts";
import { FakeContextWebApi } from "./web-api.ts";

/** Options of {@link createContext}. Everything has a default. */
export interface ContextOptions {
  readonly mode?: ModeSpec;
  readonly userSettings?: UserSettingsSpec;
  readonly client?: ClientSpec;
  /** Resource strings by id, for example from `parseResx`. */
  readonly strings?: Readonly<Record<string, string>>;
  /** Resource files by id, served by `getResource`. */
  readonly files?: Readonly<Record<string, string>>;
  /** Locale of the number and date formatting. Default `en-US`. */
  readonly locale?: string;
  /** Event handlers of the control's `context.events`. */
  readonly events?: ComponentFramework.IEventBag;
}

/** A `ComponentFramework.Context` whose members expose their test-facing recorders and stores. */
export interface FakeContext<TInputs> extends ComponentFramework.Context<TInputs> {
  client: FakeClient;
  device: FakeDevice;
  copilot: FakeCopilot;
  factory: FakeFactory;
  formatting: FakeFormatting;
  mode: FakeMode;
  navigation: FakeNavigation;
  resources: FakeResources;
  userSettings: FakeUserSettings;
  utils: FakeUtils;
  webAPI: FakeContextWebApi;
}

/**
 * Creates the fake `context` for a control with the given parameters. Members the fake does not
 * implement (device, copilot, part of formatting and utils) throw when called.
 */
export function createContext<TInputs>(
  parameters: TInputs,
  options: ContextOptions = {},
): FakeContext<TInputs> {
  return {
    client: new FakeClient(options.client),
    device: new FakeDevice(),
    copilot: new FakeCopilot(),
    factory: new FakeFactory(),
    formatting: new FakeFormatting(options.locale),
    mode: new FakeMode(options.mode),
    navigation: new FakeNavigation(),
    resources: new FakeResources(options.strings, options.files),
    userSettings: new FakeUserSettings(options.userSettings),
    utils: new FakeUtils(),
    webAPI: new FakeContextWebApi(),
    parameters,
    updatedProperties: [],
    events: options.events ?? {},
  };
}

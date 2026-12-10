// SPDX-License-Identifier: MIT
import { unsupported } from "./errors.ts";

/** Initial values of `context.userSettings`. */
export interface UserSettingsSpec {
  /** Dataverse LCID, for example 1031 for German. Default 1033. */
  readonly languageId?: number;
  readonly userId?: string;
  readonly userName?: string;
  readonly isRTL?: boolean;
  readonly securityRoles?: readonly string[];
  /** Offset returned by `getTimeZoneOffsetMinutes`. Default 0. */
  readonly timeZoneOffsetMinutes?: number;
  readonly dateFormattingInfo?: ComponentFramework.UserSettingApi.DateFormattingInfo;
  readonly numberFormattingInfo?: ComponentFramework.UserSettingApi.NumberFormattingInfo;
}

/** Default user id of the fake. */
export const DEFAULT_USER_ID = "00000000-0000-0000-0000-000000000001";

/**
 * `context.userSettings`. The formatting info objects are only available when the spec supplies them;
 * reading them otherwise throws, so a test never silently relies on made-up culture data.
 */
export class FakeUserSettings implements ComponentFramework.UserSettings {
  public languageId: number;
  public userId: string;
  public userName: string;
  public isRTL: boolean;
  public securityRoles: string[];
  private readonly offsetMinutes: number;
  private readonly dateInfo: ComponentFramework.UserSettingApi.DateFormattingInfo | undefined;
  private readonly numberInfo: ComponentFramework.UserSettingApi.NumberFormattingInfo | undefined;

  public constructor(spec: UserSettingsSpec = {}) {
    this.languageId = spec.languageId ?? 1033;
    this.userId = spec.userId ?? DEFAULT_USER_ID;
    this.userName = spec.userName ?? "Test User";
    this.isRTL = spec.isRTL ?? false;
    this.securityRoles = [...(spec.securityRoles ?? [])];
    this.offsetMinutes = spec.timeZoneOffsetMinutes ?? 0;
    this.dateInfo = spec.dateFormattingInfo;
    this.numberInfo = spec.numberFormattingInfo;
  }

  public get dateFormattingInfo(): ComponentFramework.UserSettingApi.DateFormattingInfo {
    return this.dateInfo ?? unsupported("userSettings.dateFormattingInfo (not supplied)");
  }

  public get numberFormattingInfo(): ComponentFramework.UserSettingApi.NumberFormattingInfo {
    return this.numberInfo ?? unsupported("userSettings.numberFormattingInfo (not supplied)");
  }

  public getTimeZoneOffsetMinutes(): number {
    return this.offsetMinutes;
  }
}

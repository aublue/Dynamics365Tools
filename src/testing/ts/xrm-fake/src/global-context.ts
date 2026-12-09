// SPDX-License-Identifier: MIT
import { FakeItemCollection } from "./collection.ts";
import { partialFake } from "./errors.ts";
import { XrmFakePromise } from "./promise.ts";
import type { GlobalContextSpec, UserSettingsSpec } from "./spec.ts";
import { formatFormId } from "./values.ts";

const ENGLISH = 1033;
const DEFAULT_USER_ID = "00000000-0000-0000-0000-000000000001";
const DEFAULT_CURRENCY: Xrm.LookupValue = {
  id: formatFormId("00000000-0000-0000-0000-000000000002"),
  entityType: "transactioncurrency",
  name: "Currency",
};
const WEB_CLIENT: Partial<Xrm.ClientContext> = {
  getClient: () => "Web",
  getClientState: () => "Online",
  isOffline: () => false,
  isNetworkAvailable: () => true,
};

function createUserSettings(spec: UserSettingsSpec): Xrm.UserSettings {
  const roles = spec.roles ?? [];
  const currency = spec.transactionCurrency ?? DEFAULT_CURRENCY;
  return partialFake<Xrm.UserSettings>("userSettings", {
    languageId: spec.languageId ?? ENGLISH,
    userId: formatFormId(spec.userId ?? DEFAULT_USER_ID),
    userName: spec.userName ?? "Test User",
    isRTL: spec.isRTL ?? false,
    isGuidedHelpEnabled: false,
    isHighContrastEnabled: false,
    defaultDashboardId: "",
    roles: new FakeItemCollection((role) => role.id, roles),
    securityRolePrivileges: [],
    transactionCurrency: currency,
    getTimeZoneOffsetMinutes: () => spec.timeZoneOffsetMinutes ?? 0,
  });
}

/**
 * Creates the global context returned by `Xrm.Utility.getGlobalContext()` and
 * `executionContext.getContext()`. Members without a sensible offline value throw.
 */
export function createGlobalContext(spec: GlobalContextSpec = {}): Xrm.GlobalContext {
  const userSettings = createUserSettings(spec.userSettings ?? {});
  const clientUrl = spec.clientUrl ?? "https://org.example.com";
  const orgLanguageId = spec.organizationLanguageId ?? ENGLISH;
  const autoSave = spec.isAutoSaveEnabled ?? true;
  return partialFake<Xrm.GlobalContext>("globalContext", {
    userSettings,
    client: partialFake<Xrm.ClientContext>("globalContext.client", WEB_CLIENT),
    organizationSettings: partialFake<Xrm.OrganizationSettings>("organizationSettings", {
      languageId: orgLanguageId,
      isAutoSaveEnabled: autoSave,
      uniqueName: "org",
    }),
    getClientUrl: () => clientUrl,
    getCurrentAppUrl: () => clientUrl,
    getCurrentAppName: () => XrmFakePromise.resolve(spec.appName ?? "Test App"),
    getVersion: () => "9.2.0.0",
    isOnPremise: () => false,
    getTimeZoneOffsetMinutes: () => userSettings.getTimeZoneOffsetMinutes(),
    getCurrentTheme: () => "default",
    getWebResourceUrl: (name) => `${clientUrl}/WebResources/${name}`,
    prependOrgName: (path) => path,
  });
}

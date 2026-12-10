// SPDX-License-Identifier: MIT
import { languageFromLcid, type ILanguageProvider } from "@d365tools/i18n";

/**
 * Language of the current user, read from `context.userSettings.languageId` when a text is produced.
 * The settings object is the live one of the platform, so a changed language is picked up.
 */
export class PcfLanguageProvider implements ILanguageProvider {
  constructor(private readonly userSettings: Pick<ComponentFramework.UserSettings, "languageId">) {}

  getLanguage(): string | undefined {
    return languageFromLcid(this.userSettings.languageId);
  }
}

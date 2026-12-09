// SPDX-License-Identifier: AGPL-3.0-only
// Uses generated texts the way form scripts do. The unused-key check scans this file, and the root typecheck
// compiles it against the expected TypeScript output and the i18n runtime.
import { createCatalog, StaticLanguageProvider, translate, Translator } from "@d365tools/i18n";
import {
  account_notification_saved,
  allEntries,
  dialog_confirm,
} from "../../../../tools/D365Tools.Generators.Tests/Expected/sample/generated/ts/texts.ts";

const translator = new Translator(createCatalog(allEntries), new StaticLanguageProvider("de"));

/** Placeholder values are typed: missing or unknown names do not compile. */
export const saved = translate(translator, account_notification_saved, { name: "Contoso" });

// @ts-expect-error -- "user" is not a placeholder of the text.
export const wrongParams = translate(translator, account_notification_saved, { user: "Contoso" });

export const confirmKey: string = dialog_confirm.key;

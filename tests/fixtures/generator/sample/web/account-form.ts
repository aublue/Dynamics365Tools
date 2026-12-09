// SPDX-License-Identifier: AGPL-3.0-only
// Uses generated texts the way form scripts do. The unused-key check scans this file, and the root typecheck
// compiles it against the expected TypeScript output.
import {
  account_notification_saved,
  dialog_confirm,
  type TextParams,
} from "../../../../tools/D365Tools.Generators.Tests/Expected/sample/generated/ts/texts.ts";

/** Placeholder values are typed: missing or unknown names do not compile. */
export const savedParams: TextParams<typeof account_notification_saved> = { name: "Contoso" };

// @ts-expect-error -- "user" is not a placeholder of the text.
export const wrongParams: TextParams<typeof account_notification_saved> = { user: "Contoso" };

export const confirmKey: "dialog.confirm" = dialog_confirm.key;

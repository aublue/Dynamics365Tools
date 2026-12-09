// SPDX-License-Identifier: MIT
import { createFormEntry } from "@d365tools/form-runtime";
import { AccountNameScript } from "./AccountName.script.ts";
import type { AccountMainForm } from "./AccountMainForm.types.ts";
import { CreditLimitScript } from "./CreditLimit.script.ts";
import { CreditPolicy } from "../../services/CreditPolicy.ts";

/** Registered in the form editor as `acme.forms.account.AccountMainForm.onLoad`. */
export const onLoad = createFormEntry<AccountMainForm>({
  scripts: [AccountNameScript, CreditLimitScript],
  services: [CreditPolicy],
});

// SPDX-License-Identifier: MIT
import { createFormEntry } from "@d365tools/form-runtime";
import { AccountNameScript } from "./AccountName.script.ts";
import { CreditLimitScript } from "./CreditLimit.script.ts";
import { CreditPolicy } from "../../services/CreditPolicy.ts";
import type { AccountMainForm } from "../../generated/earlybound/index.ts";

/** Registered in the form editor as `acme.forms.account.AccountMainForm.onLoad`. */
export const onLoad = createFormEntry<AccountMainForm>({
  scripts: [AccountNameScript, CreditLimitScript],
  services: [CreditPolicy],
});

// SPDX-License-Identifier: MIT
import { createFormEntry } from "@d365tools/form-runtime";
import { createValidationScript, validationMessages } from "@d365tools/validation/form";
import { AccountNameScript } from "./AccountName.script.ts";
import { CreditLimitScript } from "./CreditLimit.script.ts";
import { CreditPolicy } from "../../services/CreditPolicy.ts";
import type { AccountMainForm } from "../../generated/earlybound/index.ts";
import { accountRules } from "../../validation/account.rules.ts";
// dvt:imports

/** Registered in the form editor as `acme.forms.account.AccountMainForm.onLoad`. */
export const onLoad = createFormEntry<AccountMainForm>({
  scripts: [
    AccountNameScript,
    CreditLimitScript,
    createValidationScript<AccountMainForm>(accountRules),
    // dvt:scripts
  ],
  services: [CreditPolicy],
  translations: validationMessages,
});

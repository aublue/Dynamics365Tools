// SPDX-License-Identifier: MIT
import {
  defineTable,
  maxLength,
  pattern,
  range,
  required,
  ruleSet,
  when,
} from "@d365tools/validation";
import { Account } from "../generated/earlybound/tables/Account.ts";
import { CreditPolicy } from "../services/CreditPolicy.ts";

/** Account columns the rules read, named by the generated early-bound constants. */
export const AccountTable = defineTable(Account.EntityLogicalName, {
  [Account.Fields.Name]: "string",
  [Account.Fields.AccountNumber]: "string",
  [Account.Fields.CreditLimit]: "number",
  [Account.Fields.Revenue]: "number",
  [Account.Fields.NumberOfEmployees]: "number",
});

/** Revenue from which the number of employees is required. */
export const LARGE_ACCOUNT_REVENUE = 1_000_000;

/**
 * Rules of the account. They run on the form (field notifications, save blocked) and in the account
 * validation plug-in (through Jint), from the same source.
 */
export const accountRules = ruleSet(AccountTable, [
  required(Account.Fields.Name),
  maxLength(Account.Fields.Name, 160),
  pattern(Account.Fields.AccountNumber, /^[A-Z]{2}-[0-9]{4}$/),
  range(Account.Fields.CreditLimit, { min: 0, max: CreditPolicy.maxCreditLimit }),
  range(Account.Fields.Revenue, { min: 0 }),
  when(
    (account) => (account.revenue ?? 0) >= LARGE_ACCOUNT_REVENUE,
    required(Account.Fields.NumberOfEmployees),
  ),
]);

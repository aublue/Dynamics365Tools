// SPDX-License-Identifier: MIT
import type { FormTypeBase } from "@d365tools/form-runtime";

/** Names on the account main form. Replace with the generated form type once it is available. */
export interface AccountMainForm extends FormTypeBase {
  readonly attributes: "name" | "creditlimit";
  readonly controls: "name" | "creditlimit";
  readonly lookups: never;
  readonly tabs: never;
  readonly subgrids: never;
}

export const AccountFields = { Name: "name", CreditLimit: "creditlimit" } as const;

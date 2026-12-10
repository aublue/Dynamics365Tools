// SPDX-License-Identifier: MIT
import {
  Tokens,
  on,
  type FieldEventContext,
  type FieldHandlers,
  type IOnChange,
} from "@d365tools/form-runtime";
import type { ILogger } from "@d365tools/logging";
import { CreditPolicy } from "../../services/CreditPolicy.ts";
import { Account, type AccountMainForm } from "../../generated/earlybound/index.ts";

/** Applies the credit limit rule whenever the limit changes. */
export class CreditLimitScript implements IOnChange<AccountMainForm> {
  static scriptName = "CreditLimit";
  static readonly inject = [Tokens.Logger, CreditPolicy] as const;

  constructor(
    readonly logger: ILogger,
    private readonly policy: CreditPolicy,
  ) {}

  readonly onChange: FieldHandlers<AccountMainForm> = [
    on([Account.Fields.CreditLimit], this.limit),
  ];

  limit(context: FieldEventContext<AccountMainForm>): void {
    const attribute = context.element as Xrm.Attributes.NumberAttribute;
    const requested = attribute.getValue();
    if (requested !== null) {
      attribute.setValue(this.policy.clamp(requested));
    }
  }
}

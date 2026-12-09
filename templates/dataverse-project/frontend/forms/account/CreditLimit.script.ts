// SPDX-License-Identifier: MIT
/* eslint-disable @typescript-eslint/unbound-method -- handler lists name script methods; the loader calls them with the script as `this` */
import {
  Tokens,
  on,
  type FieldEventContext,
  type FieldHandlers,
  type IOnChange,
} from "@d365tools/form-runtime";
import type { ILogger } from "@d365tools/logging";
import { CreditPolicy } from "../../services/CreditPolicy.ts";
import { AccountFields, type AccountMainForm } from "./AccountMainForm.types.ts";

/** Applies the credit limit rule whenever the limit changes. */
export class CreditLimitScript implements IOnChange<AccountMainForm> {
  static scriptName = "CreditLimit";
  static readonly inject = [Tokens.Logger, CreditPolicy] as const;

  constructor(
    readonly logger: ILogger,
    private readonly policy: CreditPolicy,
  ) {}

  readonly onChange: FieldHandlers<AccountMainForm> = [on([AccountFields.CreditLimit], this.limit)];

  limit(context: FieldEventContext<AccountMainForm>): void {
    const attribute = context.element as Xrm.Attributes.NumberAttribute;
    const requested = attribute.getValue();
    if (requested === null) {
      return;
    }
    const allowed = this.policy.clamp(requested);
    if (allowed !== requested) {
      attribute.setValue(allowed);
      this.logger.warn("creditLimit.clamped", { requested, allowed });
    }
  }
}

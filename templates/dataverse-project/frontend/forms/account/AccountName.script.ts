// SPDX-License-Identifier: MIT
/* eslint-disable @typescript-eslint/unbound-method -- handler lists name script methods; the loader calls them with the script as `this` */
import {
  Tokens,
  on,
  type FieldEventContext,
  type FieldHandlers,
  type IOnChange,
  type IOnLoad,
  type LoadEventContext,
} from "@d365tools/form-runtime";
import type { ILogger } from "@d365tools/logging";
import { AccountFields, type AccountMainForm } from "./AccountMainForm.types.ts";

/** Keeps the account name free of leading and trailing blanks. */
export class AccountNameScript implements IOnLoad<AccountMainForm>, IOnChange<AccountMainForm> {
  static scriptName = "AccountName";
  static readonly inject = [Tokens.Logger] as const;

  constructor(readonly logger: ILogger) {}

  readonly onChange: FieldHandlers<AccountMainForm> = [on([AccountFields.Name], this.trim)];

  onLoad(context: LoadEventContext<AccountMainForm>): void {
    const attribute = context.formContext.getAttribute<Xrm.Attributes.StringAttribute>("name");
    if (attribute !== null) {
      this.trimAttribute(attribute);
    }
  }

  trim(context: FieldEventContext<AccountMainForm>): void {
    this.trimAttribute(context.element as Xrm.Attributes.StringAttribute);
  }

  private trimAttribute(attribute: Xrm.Attributes.StringAttribute): void {
    const value = attribute.getValue();
    if (value !== null && value !== value.trim()) {
      attribute.setValue(value.trim());
      this.logger.debug("accountName.trimmed");
    }
  }
}

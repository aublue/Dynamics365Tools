// SPDX-License-Identifier: MIT
import type { ILogger } from "@d365tools/logging";
import type { FormTypeBase } from "./form-types.ts";
import { LogKeys } from "./messages.ts";
import { Tokens } from "./tokens.ts";

/**
 * Writes column values of the form. `setValue` of the platform does not raise OnChange; this
 * service does, so dependent handlers run without a hidden ordering trick in the script.
 */
export interface IFieldWriter<TForm extends FormTypeBase = FormTypeBase> {
  /**
   * Sets the value and raises the OnChange event of the column, so its handlers run.
   * Returns false (and logs a warning) when the form has no such column.
   */
  setAndNotify(name: TForm["attributes"], value: unknown): boolean;
}

/** Default {@link IFieldWriter}, registered under `Tokens.FieldWriter` for form scripts. */
export class FieldWriter implements IFieldWriter {
  public static readonly inject = [Tokens.FormContext, Tokens.Logger] as const;

  public constructor(
    private readonly formContext: Xrm.FormContext,
    private readonly logger: ILogger,
  ) {}

  public setAndNotify(name: string, value: unknown): boolean {
    const attribute = this.formContext.getAttribute(name);
    if (attribute === null) {
      this.logger.warn(LogKeys.elementMissing, { event: "setAndNotify", name });
      return false;
    }
    attribute.setValue(value as never);
    attribute.fireOnChange();
    return true;
  }
}

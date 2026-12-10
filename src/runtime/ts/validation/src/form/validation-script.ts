// SPDX-License-Identifier: MIT
import { D365Error, formatErrorMessage } from "@d365tools/errors";
import {
  Tokens,
  on,
  type FieldEventContext,
  type FieldHandlers,
  type FormScriptClass,
  type FormTypeBase,
  type IOnChange,
  type IOnSave,
  type SaveEventContext,
} from "@d365tools/form-runtime";
import type { ITranslator, TranslationKey } from "@d365tools/i18n";
import type { ILogger } from "@d365tools/logging";
import type { ValidationFailure } from "../core/types.ts";
import type { RuleSet } from "../core/validator.ts";
import { readSnapshot } from "./snapshot.ts";

/** Prefix of the id of the control notification a failure is shown with; the column name follows. */
export const VALIDATION_NOTIFICATION_PREFIX = "d365tools.validation.";

/** Log keys of the validation script. */
export const ValidationLogKeys = {
  saveBlocked: "validation.saveBlocked",
} as const;

/** Options of {@link createValidationScript}. */
export interface ValidationScriptOptions<TForm extends FormTypeBase> {
  /** Columns whose OnChange validates them. Default: every column of the rule set's table. */
  readonly fields?: readonly TForm["attributes"][];
}

/** The error of a failure, carrying its key and placeholder values. */
export function toError(failure: ValidationFailure): D365Error {
  return new D365Error(failure.key as TranslationKey, failure.args);
}

/**
 * Creates the form script that runs a rule set on the form. On change of a column it shows or
 * clears the notification of that column. On save it shows the failures of every column on the
 * form and cancels the save with the first failure. Texts come from the injected translator, so
 * add `validationMessages` and the texts of custom keys to the `translations` of the form entry.
 */
export function createValidationScript<TForm extends FormTypeBase>(
  rules: RuleSet,
  options: ValidationScriptOptions<TForm> = {},
): FormScriptClass<TForm> {
  const fields = (options.fields ?? Object.keys(rules.table.columns)) as TForm["attributes"][];

  class ValidationScript implements IOnChange<TForm>, IOnSave<TForm> {
    static readonly scriptName = `Validation.${rules.table.logicalName}`;
    static readonly inject = [Tokens.Logger, Tokens.Translator] as const;

    constructor(
      readonly logger: ILogger,
      private readonly translator: ITranslator,
    ) {}

    readonly onChange: FieldHandlers<TForm> = [on(fields, this.validateField)];

    /** Validates the record and updates the notification of the changed column. */
    validateField(context: FieldEventContext<TForm>): void {
      const failures = rules.validate(readSnapshot(context.formContext, rules.table));
      this.show(context.formContext, context.name, failures);
    }

    /** Shows the failures of every column and cancels the save when there is one. */
    onSave(context: SaveEventContext<TForm>): void {
      const failures = rules.validate(readSnapshot(context.formContext, rules.table));
      for (const name of Object.keys(rules.table.columns)) {
        this.show(context.formContext, name, failures);
      }
      const [first] = failures;
      if (first !== undefined) {
        this.logger.info(ValidationLogKeys.saveBlocked, {
          keys: failures.map((failure) => failure.key),
        });
        context.preventDefault(toError(first));
      }
    }

    private show(
      formContext: Xrm.FormContext,
      name: string,
      failures: readonly ValidationFailure[],
    ): void {
      const attribute = formContext.getAttribute(name);
      if (attribute === null) {
        return;
      }
      const failure = failures.find((candidate) => candidate.field === name);
      const id = VALIDATION_NOTIFICATION_PREFIX + name;
      const text =
        failure === undefined ? "" : formatErrorMessage(this.translator, toError(failure));
      attribute.controls.forEach((control) => {
        if (failure === undefined) {
          control.clearNotification(id);
        } else {
          control.setNotification(text, id);
        }
      });
    }
  }

  return ValidationScript;
}

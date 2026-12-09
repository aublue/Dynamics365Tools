// SPDX-License-Identifier: MIT
import { FakeItemCollection, byName } from "./collection.ts";
import { XrmFakeError } from "./errors.ts";
import { FakeEventContext, HandlerList, runSync, type EventHost } from "./events.ts";
import type { AttributeSpec, NumberAttributeSpec } from "./spec.ts";
import { copyValue, hasShapeOf, valuesEqual, type AttributeValue } from "./values.ts";

/** What a column needs from its form. */
export interface AttributeHost extends EventHost {
  readonly entity: Xrm.Entity;
}

const defaultFormats: Partial<
  Record<Xrm.Attributes.AttributeType, Xrm.Attributes.AttributeFormat>
> = {
  string: "text",
  memo: "textarea",
  integer: "none",
  datetime: "date",
};

/** The client API returns null for columns without a format, although its declaration omits null. */
const NO_FORMAT = null as unknown as Xrm.Attributes.AttributeFormat;

function isNumberSpec(spec: AttributeSpec): spec is NumberAttributeSpec {
  return ["integer", "decimal", "double", "money"].includes(spec.type);
}

function specFormat(spec: AttributeSpec): Xrm.Attributes.AttributeFormat | undefined {
  return "format" in spec ? spec.format : undefined;
}

/**
 * Fake column. One class covers every column type; members that only exist on some types
 * (for example `getOptions`) throw an {@link XrmFakeError} on the others.
 */
export class FakeAttribute implements Xrm.Attributes.Attribute {
  public readonly controls = new FakeItemCollection<Xrm.Controls.StandardControl>(byName);
  private readonly changeHandlers = new HandlerList<Xrm.Events.Attribute.ChangeEventHandler>();
  private value: AttributeValue | null;
  private baseline: AttributeValue | null;
  private readonly initialValue: AttributeValue | null;
  private requiredLevel: Xrm.Attributes.RequirementLevel;
  private submitMode: Xrm.SubmitMode;
  private precision: number;
  private validity: { readonly isValid: boolean; readonly message?: string } = { isValid: true };

  public constructor(
    private readonly name: string,
    private readonly spec: AttributeSpec,
    private readonly host: AttributeHost,
  ) {
    const value = (spec.value ?? null) as AttributeValue | null;
    this.assertAccepts(value);
    this.value = copyValue(value);
    this.baseline = copyValue(value);
    this.initialValue = copyValue(value);
    this.requiredLevel = spec.requiredLevel ?? "none";
    this.submitMode = spec.submitMode ?? "dirty";
    this.precision = isNumberSpec(spec) ? (spec.precision ?? 2) : 0;
  }

  public getName(): string {
    return this.name;
  }

  public getAttributeType(): Xrm.Attributes.AttributeType {
    return this.spec.type;
  }

  public getFormat(): Xrm.Attributes.AttributeFormat {
    // The client API returns null for columns without a format.
    return specFormat(this.spec) ?? defaultFormats[this.spec.type] ?? NO_FORMAT;
  }

  public getParent(): Xrm.Entity {
    return this.host.entity;
  }

  public getValue(): AttributeValue | null {
    return copyValue(this.value);
  }

  /** Changes the value like script code does: OnChange is not fired. */
  public setValue(value: AttributeValue | null): void {
    this.assertAccepts(value);
    this.value = copyValue(value);
  }

  /** Simulates a user edit: sets the value and fires OnChange. */
  public simulateUserInput(value: AttributeValue | null): void {
    this.setValue(value);
    this.fireOnChange();
  }

  public getInitialValue(): AttributeValue | null {
    return copyValue(this.initialValue);
  }

  public getIsDirty(): boolean {
    return !valuesEqual(this.value, this.baseline);
  }

  /** Marks the current value as saved (used by the save pipeline). */
  public markSaved(): void {
    this.baseline = copyValue(this.value);
  }

  public addOnChange(handler: Xrm.Events.Attribute.ChangeEventHandler): void {
    this.changeHandlers.add(handler);
  }

  public removeOnChange(handler: Xrm.Events.Attribute.ChangeEventHandler): void {
    this.changeHandlers.remove(handler);
  }

  public fireOnChange(): void {
    runSync(this.changeHandlers.snapshot(), new FakeEventContext(this.host, this, null));
  }

  public getRequiredLevel(): Xrm.Attributes.RequirementLevel {
    return this.requiredLevel;
  }

  public setRequiredLevel(requirementLevel: Xrm.Attributes.RequirementLevel): void {
    this.requiredLevel = requirementLevel;
  }

  public getSubmitMode(): Xrm.SubmitMode {
    return this.submitMode;
  }

  public setSubmitMode(submitMode: Xrm.SubmitMode): void {
    this.submitMode = submitMode;
  }

  public getUserPrivilege(): Xrm.Privilege {
    return { canRead: true, canUpdate: true, canCreate: true };
  }

  public setIsValid(isValid: boolean, message?: string): void {
    this.validity = message === undefined ? { isValid } : { isValid, message };
  }

  /** Validity as last set through `setIsValid`. */
  public getValidity(): { readonly isValid: boolean; readonly message?: string } {
    return this.validity;
  }

  public getMaxLength(): number {
    return this.spec.type === "string" || this.spec.type === "memo"
      ? (this.spec.maxLength ?? 100)
      : this.notOn("getMaxLength");
  }

  public getMin(): number {
    return this.numberSpec("getMin").min ?? Number.MIN_SAFE_INTEGER;
  }

  public getMax(): number {
    return this.numberSpec("getMax").max ?? Number.MAX_SAFE_INTEGER;
  }

  public getPrecision(): number {
    this.numberSpec("getPrecision");
    return this.precision;
  }

  public setPrecision(precision: number): void {
    this.numberSpec("setPrecision");
    this.precision = precision;
  }

  public getIsPartyList(): boolean {
    return this.spec.type === "lookup"
      ? (this.spec.isPartyList ?? false)
      : this.notOn("getIsPartyList");
  }

  /** Lookup targets declared in the spec. */
  public getTargets(): readonly string[] {
    return this.spec.type === "lookup" ? (this.spec.targets ?? []) : this.notOn("getTargets");
  }

  public getOptions(): Xrm.OptionSetValue[] {
    return this.optionList("getOptions").map((option) => ({ ...option }));
  }

  public getOption(valueOrLabel: number | string): Xrm.OptionSetValue | null {
    const match = this.optionList("getOption").find(
      (option) => option.value === valueOrLabel || option.text === valueOrLabel,
    );
    return match === undefined ? null : { ...match };
  }

  public getSelectedOption(): Xrm.OptionSetValue | Xrm.OptionSetValue[] | null {
    return this.selected("getSelectedOption");
  }

  public getText(): string | string[] | null {
    const selected = this.selected("getText");
    if (Array.isArray(selected)) {
      return selected.map((option) => option.text);
    }
    return selected?.text ?? null;
  }

  private selected(member: string): Xrm.OptionSetValue | Xrm.OptionSetValue[] | null {
    const options = this.optionList(member);
    const pick = (value: number): Xrm.OptionSetValue | undefined =>
      options.find((option) => option.value === value);
    if (Array.isArray(this.value)) {
      // Values are validated against the options, so every pick succeeds.
      return (this.value as number[]).map(pick) as Xrm.OptionSetValue[];
    }
    return pick(this.value as number) ?? null;
  }

  private assertAccepts(value: unknown): void {
    if (value === null) {
      return;
    }
    if (!hasShapeOf(this.spec.type, value)) {
      throw new XrmFakeError(
        `Attribute '${this.name}' of type '${this.spec.type}' cannot hold ${JSON.stringify(value)}.`,
      );
    }
    this.assertKnownOptions(value);
  }

  private assertKnownOptions(value: unknown): void {
    if (!("options" in this.spec)) {
      return;
    }
    const known = new Set(this.spec.options.map((option) => option.value));
    const unknown = [value].flat().filter((v) => !known.has(v as number));
    if (unknown.length > 0) {
      throw new XrmFakeError(
        `Attribute '${this.name}' has no option with value ${unknown.map(String).join(", ")}.`,
      );
    }
  }

  private optionList(member: string): readonly Xrm.OptionSetValue[] {
    return "options" in this.spec ? this.spec.options : this.notOn(member);
  }

  private numberSpec(member: string): NumberAttributeSpec {
    return isNumberSpec(this.spec) ? this.spec : this.notOn(member);
  }

  private notOn(member: string): never {
    throw new XrmFakeError(
      `${member} is not available on attribute '${this.name}' of type '${this.spec.type}'.`,
    );
  }
}

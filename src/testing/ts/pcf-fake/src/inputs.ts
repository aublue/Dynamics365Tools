// SPDX-License-Identifier: MIT
import { dataSetProperty, type DataSetOptions } from "./dataset.ts";
import {
  dateTimeProperty,
  decimalProperty,
  lookupProperty,
  optionSetProperty,
  stringProperty,
  twoOptionsProperty,
  wholeNumberProperty,
  type LookupOptions,
  type PropertyOptions,
} from "./properties.ts";

/** Names of the properties of `T` whose type is (a subtype of) `V`. */
export type KeysOfType<T, V> = {
  [K in keyof T & string]: T[K] extends V ? K : never;
}[keyof T & string];

type StringKey<T> = KeysOfType<T, ComponentFramework.PropertyTypes.StringProperty>;
type WholeKey<T> = KeysOfType<T, ComponentFramework.PropertyTypes.WholeNumberProperty>;
type DecimalKey<T> = KeysOfType<T, ComponentFramework.PropertyTypes.DecimalNumberProperty>;
type TwoOptionsKey<T> = KeysOfType<T, ComponentFramework.PropertyTypes.TwoOptionsProperty>;
type OptionSetKey<T> = KeysOfType<T, ComponentFramework.PropertyTypes.OptionSetProperty>;
type DateTimeKey<T> = KeysOfType<T, ComponentFramework.PropertyTypes.DateTimeProperty>;
type LookupKey<T> = KeysOfType<T, ComponentFramework.PropertyTypes.LookupProperty>;
type DataSetKey<T> = KeysOfType<T, ComponentFramework.PropertyTypes.DataSet>;

/**
 * Fluent builder of the `parameters` object, typed by the control's generated `IInputs`. Each method
 * only accepts the properties of `IInputs` that have the matching platform type, so a text value for a
 * number input does not compile. Properties that are never set are absent, as for an unbound input.
 */
export class InputsBuilder<TInputs extends object> {
  private readonly values: Record<string, unknown>;
  private readonly touched = new Set<string>();

  public constructor(initial: Partial<TInputs> = {}) {
    this.values = { ...initial };
  }

  /** Names set through this builder, in the order they were first set. */
  public get changedKeys(): string[] {
    return [...this.touched];
  }

  /** Sets a property to a ready-made value. */
  public set<K extends keyof TInputs & string>(key: K, value: TInputs[K]): this {
    return this.put(key, value);
  }

  public singleLine(
    key: StringKey<TInputs>,
    raw: string | null,
    options?: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.StringMetadata>,
  ): this {
    return this.put(key, stringProperty(raw, options));
  }

  public wholeNumber(
    key: WholeKey<TInputs>,
    raw: number | null,
    options?: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.WholeNumberMetadata>,
  ): this {
    return this.put(key, wholeNumberProperty(raw, options));
  }

  public decimal(
    key: DecimalKey<TInputs>,
    raw: number | null,
    options?: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.DecimalNumberMetadata>,
  ): this {
    return this.put(key, decimalProperty(raw, options));
  }

  public twoOptions(
    key: TwoOptionsKey<TInputs>,
    raw: boolean,
    options?: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.TwoOptionMetadata>,
  ): this {
    return this.put(key, twoOptionsProperty(raw, options));
  }

  public optionSet(
    key: OptionSetKey<TInputs>,
    raw: number | null,
    options?: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.OptionSetMetadata>,
  ): this {
    return this.put(key, optionSetProperty(raw, options));
  }

  public dateTime(
    key: DateTimeKey<TInputs>,
    raw: Date | null,
    options?: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.DateTimeMetadata>,
  ): this {
    return this.put(key, dateTimeProperty(raw, options));
  }

  public lookup(
    key: LookupKey<TInputs>,
    raw: readonly ComponentFramework.LookupValue[],
    options?: LookupOptions,
  ): this {
    return this.put(key, lookupProperty(raw, options));
  }

  public dataSet(key: DataSetKey<TInputs>, options?: DataSetOptions): this {
    return this.put(key, dataSetProperty(options));
  }

  /** The parameters object. */
  public build(): TInputs {
    return { ...this.values } as TInputs;
  }

  private put(key: string, value: unknown): this {
    this.values[key] = value;
    this.touched.add(key);
    return this;
  }
}

/** Starts an {@link InputsBuilder}, optionally from existing parameters. */
export function inputsFor<TInputs extends object>(
  initial: Partial<TInputs> = {},
): InputsBuilder<TInputs> {
  return new InputsBuilder<TInputs>(initial);
}

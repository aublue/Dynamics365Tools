// SPDX-License-Identifier: MIT

type Property = ComponentFramework.PropertyTypes.Property;

/** Members every property builder accepts besides the raw value. */
export interface PropertyOptions<TAttributes = Property["attributes"]> {
  /** Display text. Default: a plain rendering of the raw value. */
  readonly formatted?: string;
  /** Marks the value invalid, as the platform does for input it could not parse. */
  readonly error?: boolean;
  readonly errorMessage?: string;
  readonly security?: ComponentFramework.PropertyHelper.SecurityValues;
  /** Field metadata (`attributes`) the control reads, for example `MaxLength` or option lists. */
  readonly attributes?: TAttributes;
  /** Overrides the manifest type string, for example `SingleLine.Email` instead of `SingleLine.Text`. */
  readonly type?: string;
}

/** The members common to all properties. `attributes` is typed per property by the factories. */
interface Base {
  readonly type: string;
  readonly error: boolean;
  readonly errorMessage: string;
  readonly formatted?: string;
  readonly security?: ComponentFramework.PropertyHelper.SecurityValues;
  readonly attributes?: never;
}

function base(
  type: string,
  formatted: string | undefined,
  options: PropertyOptions<unknown>,
): Base {
  const display = options.formatted ?? formatted;
  return {
    type: options.type ?? type,
    error: options.error ?? false,
    errorMessage: options.errorMessage ?? "",
    ...(display === undefined ? {} : { formatted: display }),
    ...(options.security === undefined ? {} : { security: options.security }),
    ...(options.attributes === undefined ? {} : { attributes: options.attributes as never }),
  };
}

/** A text property (`SingleLine.Text`, `Multiple`, ...). */
export function stringProperty(
  raw: string | null,
  options: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.StringMetadata> = {},
): ComponentFramework.PropertyTypes.StringProperty {
  return { ...base("SingleLine.Text", raw ?? undefined, options), raw };
}

function numberProperty(
  type: string,
  raw: number | null,
  options: PropertyOptions<unknown>,
): ComponentFramework.PropertyTypes.NumberProperty & Base {
  return { ...base(type, raw === null ? undefined : String(raw), options), raw };
}

/** A whole number property (`Whole.None`). */
export function wholeNumberProperty(
  raw: number | null,
  options: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.WholeNumberMetadata> = {},
): ComponentFramework.PropertyTypes.WholeNumberProperty {
  return numberProperty("Whole.None", raw, options);
}

/** A decimal number property (`Decimal`). */
export function decimalProperty(
  raw: number | null,
  options: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.DecimalNumberMetadata> = {},
): ComponentFramework.PropertyTypes.DecimalNumberProperty {
  return numberProperty("Decimal", raw, options);
}

/** A two options (boolean) property. */
export function twoOptionsProperty(
  raw: boolean,
  options: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.TwoOptionMetadata> = {},
): ComponentFramework.PropertyTypes.TwoOptionsProperty {
  return { ...base("TwoOptions", String(raw), options), raw };
}

/** An option set property; `null` means no option is selected. */
export function optionSetProperty(
  raw: number | null,
  options: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.OptionSetMetadata> = {},
): ComponentFramework.PropertyTypes.OptionSetProperty {
  const label = options.attributes?.Options.find((option) => option.Value === raw)?.Label;
  return { ...base("OptionSet", label, options), raw };
}

/** A date and time property. The default display text is the ISO instant. */
export function dateTimeProperty(
  raw: Date | null,
  options: PropertyOptions<ComponentFramework.PropertyHelper.FieldPropertyMetadata.DateTimeMetadata> = {},
): ComponentFramework.PropertyTypes.DateTimeProperty {
  return { ...base("DateAndTime.DateAndTime", raw?.toISOString(), options), raw };
}

/** Options of {@link lookupProperty}. */
export interface LookupOptions extends PropertyOptions<undefined> {
  /** Table the lookup targets. Default: the table of the first value, else an empty string. */
  readonly targetEntityType?: string;
  readonly viewId?: string;
}

/** A lookup property; an empty array means no record is selected. */
export function lookupProperty(
  raw: readonly ComponentFramework.LookupValue[],
  options: LookupOptions = {},
): ComponentFramework.PropertyTypes.LookupProperty {
  const target = options.targetEntityType ?? raw[0]?.entityType ?? "";
  const viewId = options.viewId ?? "";
  return {
    ...base("Lookup.Simple", raw[0]?.name, options),
    raw: [...raw],
    getTargetEntityType: () => target,
    getViewId: () => viewId,
  };
}

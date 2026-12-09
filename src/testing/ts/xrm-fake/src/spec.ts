// SPDX-License-Identifier: MIT

interface AttributeSpecBase {
  readonly requiredLevel?: Xrm.Attributes.RequirementLevel;
  readonly submitMode?: Xrm.SubmitMode;
}

export interface TextAttributeSpec extends AttributeSpecBase {
  readonly type: "string" | "memo";
  readonly value?: string | null;
  readonly maxLength?: number;
  readonly format?: Xrm.Attributes.StringAttributeFormat;
}

export interface NumberAttributeSpec extends AttributeSpecBase {
  readonly type: "integer" | "decimal" | "double" | "money";
  readonly value?: number | null;
  readonly min?: number;
  readonly max?: number;
  readonly precision?: number;
}

export interface BooleanAttributeSpec extends AttributeSpecBase {
  readonly type: "boolean";
  readonly value?: boolean | null;
}

export interface OptionSetAttributeSpec extends AttributeSpecBase {
  readonly type: "optionset";
  readonly value?: number | null;
  readonly options: readonly Xrm.OptionSetValue[];
}

export interface MultiSelectOptionSetAttributeSpec extends AttributeSpecBase {
  readonly type: "multiselectoptionset";
  readonly value?: readonly number[] | null;
  readonly options: readonly Xrm.OptionSetValue[];
}

export interface DateTimeAttributeSpec extends AttributeSpecBase {
  readonly type: "datetime";
  readonly value?: Date | null;
  readonly format?: Xrm.Attributes.DateAttributeFormat;
}

export interface LookupAttributeSpec extends AttributeSpecBase {
  readonly type: "lookup";
  readonly value?: readonly Xrm.LookupValue[] | null;
  /** Logical names of the tables the lookup can point to. */
  readonly targets?: readonly string[];
  readonly isPartyList?: boolean;
}

/** Declares one column on the fake form. */
export type AttributeSpec =
  | TextAttributeSpec
  | NumberAttributeSpec
  | BooleanAttributeSpec
  | OptionSetAttributeSpec
  | MultiSelectOptionSetAttributeSpec
  | DateTimeAttributeSpec
  | LookupAttributeSpec;

interface ControlSpecBase {
  readonly label?: string;
  readonly visible?: boolean;
}

/** A field control bound to a column. */
export interface FieldControlSpec extends ControlSpecBase {
  readonly type?: "standard";
  /** Column the control is bound to. */
  readonly attribute: string;
  readonly disabled?: boolean;
}

/** A subgrid control. */
export interface SubgridControlSpec extends ControlSpecBase {
  readonly type: "subgrid";
  /** Logical name of the table listed in the subgrid. */
  readonly entityName?: string;
}

export type ControlSpec = FieldControlSpec | SubgridControlSpec;

export interface SectionSpec {
  readonly label?: string;
  readonly visible?: boolean;
  /** Names of the controls placed in this section, in display order. */
  readonly controls?: readonly string[];
}

export interface TabSpec {
  readonly label?: string;
  readonly visible?: boolean;
  readonly displayState?: Xrm.DisplayState;
  readonly sections?: Readonly<Record<string, SectionSpec>>;
}

/** Values the fake global context reports through `userSettings`. All are optional. */
export interface UserSettingsSpec {
  readonly languageId?: number;
  readonly userId?: string;
  readonly userName?: string;
  readonly securityRoles?: readonly string[];
  readonly roles?: readonly Xrm.LookupValue[];
  readonly timeZoneOffsetMinutes?: number;
  readonly isRTL?: boolean;
  readonly transactionCurrency?: Xrm.LookupValue;
}

/** Options for the fake global context. */
export interface GlobalContextSpec {
  readonly userSettings?: UserSettingsSpec;
  readonly organizationLanguageId?: number;
  readonly clientUrl?: string;
  readonly appName?: string;
  readonly isAutoSaveEnabled?: boolean;
}

/** An entry of the form selector. */
export interface FormItemSpec {
  readonly id: string;
  readonly label: string;
  readonly visible?: boolean;
}

/** Declarative description of the form a test runs against. */
export interface FormSpec extends GlobalContextSpec {
  readonly entityName: string;
  /** Record id; omit for a create form. */
  readonly id?: string;
  /** Column whose value `getPrimaryAttributeValue()` returns. */
  readonly primaryAttribute?: string;
  readonly attributes?: Readonly<Record<string, AttributeSpec>>;
  /** Extra or customized controls. Every column without a control of the same name gets one automatically. */
  readonly controls?: Readonly<Record<string, ControlSpec>>;
  readonly tabs?: Readonly<Record<string, TabSpec>>;
  /** Defaults to Update (2) when an id is given, otherwise Create (1). */
  readonly formType?: XrmEnum.FormType;
  /** Entries of the form selector; the first one is the current form. */
  readonly forms?: readonly FormItemSpec[];
  /** Limit for promises returned by OnLoad and OnSave handlers, in milliseconds. Default 10 000. */
  readonly asyncTimeoutMs?: number;
  /** Business process flow shown on the form. */
  readonly process?: ProcessSpec;
}

/** A stage of the fake business process flow. */
export interface ProcessStageSpec {
  readonly id: string;
  readonly name: string;
  /** Table the stage belongs to. Defaults to the table of the form. */
  readonly entityName?: string;
  /** Value of `getCategory().getValue()`. Defaults to 0. */
  readonly category?: number;
}

/** The business process flow of a form. Without one `formContext.data.process` has no active process. */
export interface ProcessSpec {
  readonly id: string;
  readonly name: string;
  readonly status?: Xrm.ProcessFlow.ProcessStatus;
  readonly stages: readonly ProcessStageSpec[];
  /** Id of the active stage. Defaults to the first stage. */
  readonly activeStage?: string;
}

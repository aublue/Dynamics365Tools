// SPDX-License-Identifier: MIT
import type { D365Error } from "@d365tools/errors";

/**
 * Shape of a generated form type. Every member is a union of the names that exist on one concrete
 * form, so handler lists can only name parts the form really has. The generator emits one such
 * type per form.
 */
export interface FormTypeBase {
  /** Logical names of the columns on the form. */
  readonly attributes: string;
  /** Names of all controls on the form. */
  readonly controls: string;
  /** Names of the lookup controls (subset of `controls`). */
  readonly lookups: string;
  /** Names of the tabs. */
  readonly tabs: string;
  /** Names of the subgrid controls (subset of `controls`). */
  readonly subgrids: string;
}

declare const formBrand: unique symbol;

/**
 * The form context of a form type: its `formContext` member when it has one (generated form types
 * declare a context whose `getAttribute` and `getControl` accept only the names on the form),
 * otherwise the platform form context.
 */
export type FormContextOf<TForm extends FormTypeBase> = TForm extends {
  readonly formContext: infer TContext;
}
  ? TContext
  : Xrm.FormContext;

/** The form context of a form type, tagged with the form type it belongs to. */
export type TypedFormContext<TForm extends FormTypeBase> = FormContextOf<TForm> & {
  readonly [formBrand]?: TForm;
};

/** Context every handler receives: the typed form context and the platform event context. */
export interface FormEventContext<
  TForm extends FormTypeBase,
  TEvent extends Xrm.Events.EventContext = Xrm.Events.EventContext,
> {
  readonly formContext: TypedFormContext<TForm>;
  readonly executionContext: TEvent;
}

/** Context of `onLoad`. */
export type LoadEventContext<TForm extends FormTypeBase> = FormEventContext<
  TForm,
  Xrm.Events.LoadEventContext
>;

/** Context of `onDataLoad`. */
export interface DataLoadEventContext<TForm extends FormTypeBase> extends FormEventContext<TForm> {
  /** 1 initial load, 2 save, 3 refresh. */
  readonly dataLoadState: XrmEnum.FormDataLoadState;
}

/** Context of `onSave`. */
export interface SaveEventContext<TForm extends FormTypeBase> extends FormEventContext<
  TForm,
  Xrm.Events.SaveEventContext
> {
  readonly saveMode: XrmEnum.SaveMode;
  /**
   * Cancels the save; later `onSave` handlers do not run. With an error the user sees its
   * translated text as a form notification.
   */
  preventDefault(error?: D365Error): void;
}

/** Context of `onPostSave`. */
export type PostSaveEventContext<TForm extends FormTypeBase> = FormEventContext<
  TForm,
  Xrm.Events.PostSaveEventContext
>;

/** Context of handlers bound to a named part of the form (column, control, tab, subgrid). */
export interface ElementEventContext<
  TForm extends FormTypeBase,
  TName extends string,
  TElement,
  TEvent extends Xrm.Events.EventContext = Xrm.Events.EventContext,
> extends FormEventContext<TForm, TEvent> {
  /** Name of the part the handler was registered for. */
  readonly name: TName;
  /** The part the handler was registered for. */
  readonly element: TElement;
}

export type FieldEventContext<TForm extends FormTypeBase> = ElementEventContext<
  TForm,
  TForm["attributes"],
  Xrm.Attributes.Attribute
>;
export type PreSearchEventContext<TForm extends FormTypeBase> = ElementEventContext<
  TForm,
  TForm["lookups"],
  Xrm.Controls.LookupControl
>;
export type LookupTagClickEventContext<TForm extends FormTypeBase> = ElementEventContext<
  TForm,
  TForm["lookups"],
  Xrm.Controls.LookupControl,
  Xrm.Events.LookupTagClickEventContext
>;
export type OutputChangeEventContext<TForm extends FormTypeBase> = ElementEventContext<
  TForm,
  TForm["controls"],
  Xrm.Controls.StandardControl
>;
export type TabEventContext<TForm extends FormTypeBase> = ElementEventContext<
  TForm,
  TForm["tabs"],
  Xrm.Controls.Tab
>;
export type SubgridEventContext<TForm extends FormTypeBase> = ElementEventContext<
  TForm,
  TForm["subgrids"],
  Xrm.Controls.GridControl
>;
export type StageChangeEventContext<TForm extends FormTypeBase> = FormEventContext<
  TForm,
  Xrm.Events.StageChangeEventContext
>;
export type StageSelectedEventContext<TForm extends FormTypeBase> = FormEventContext<
  TForm,
  Xrm.Events.StageSelectedEventContext
>;
export type ProcessStatusChangeEventContext<TForm extends FormTypeBase> = FormEventContext<
  TForm,
  Xrm.Events.ProcessStatusChangedEventContext
>;

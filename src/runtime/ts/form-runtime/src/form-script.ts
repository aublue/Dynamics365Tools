// SPDX-License-Identifier: MIT
import type { Class } from "@d365tools/di";
import type { ILogger } from "@d365tools/logging";
import type {
  DataLoadEventContext,
  FieldEventContext,
  FormTypeBase,
  LoadEventContext,
  LookupTagClickEventContext,
  OutputChangeEventContext,
  PostSaveEventContext,
  PreSearchEventContext,
  ProcessStatusChangeEventContext,
  SaveEventContext,
  StageChangeEventContext,
  StageSelectedEventContext,
  SubgridEventContext,
  TabEventContext,
} from "./form-types.ts";

/**
 * One entry of a handler list: the named parts it applies to, the script method to call and extra
 * arguments for it. The loader calls `handler` with the script as `this`, so no `bind` is needed.
 * Create entries with {@link on} to have `params` checked against the handler signature.
 */
export interface HandlerEntry<TName extends string, TContext> {
  readonly fields: readonly TName[];
  readonly handler: (context: TContext, ...params: never[]) => unknown;
  readonly params?: readonly unknown[];
  /**
   * Runs the handler once per field during the form's `onLoad`, right after the `onLoad` of its
   * script. Honored for `onChange` entries only. Set it with {@link runOnLoad}.
   */
  readonly runOnLoad?: boolean;
}

/**
 * Marks a handler list entry to run once during the form's `onLoad` in addition to its event, for
 * example to show or hide fields depending on their current value:
 * `runOnLoad(on([Account.Fields.Name], this.updateDescription))`.
 */
export function runOnLoad<TName extends string, TContext>(
  entry: HandlerEntry<TName, TContext>,
): HandlerEntry<TName, TContext> {
  return { ...entry, runOnLoad: true };
}

/**
 * Creates a handler list entry. `params` must match the handler's parameters after the context
 * (count and types).
 */
export function on<TName extends string, TContext, TParams extends readonly unknown[]>(
  fields: readonly TName[],
  handler: (context: TContext, ...params: TParams) => unknown,
  ...params: TParams
): HandlerEntry<TName, TContext> {
  return {
    fields,
    handler: handler as unknown as HandlerEntry<TName, TContext>["handler"],
    params,
  };
}

export type FieldHandlers<TForm extends FormTypeBase> = readonly HandlerEntry<
  TForm["attributes"],
  FieldEventContext<TForm>
>[];
export type PreSearchHandlers<TForm extends FormTypeBase> = readonly HandlerEntry<
  TForm["lookups"],
  PreSearchEventContext<TForm>
>[];
export type LookupTagClickHandlers<TForm extends FormTypeBase> = readonly HandlerEntry<
  TForm["lookups"],
  LookupTagClickEventContext<TForm>
>[];
export type OutputChangeHandlers<TForm extends FormTypeBase> = readonly HandlerEntry<
  TForm["controls"],
  OutputChangeEventContext<TForm>
>[];
export type TabHandlers<TForm extends FormTypeBase> = readonly HandlerEntry<
  TForm["tabs"],
  TabEventContext<TForm>
>[];
export type SubgridHandlers<TForm extends FormTypeBase> = readonly HandlerEntry<
  TForm["subgrids"],
  SubgridEventContext<TForm>
>[];

/** Runs once per form instance, on the initial load. May return a promise. */
export interface IOnLoad<TForm extends FormTypeBase> {
  onLoad(context: LoadEventContext<TForm>): unknown;
}
/** Runs whenever form data is loaded: initially (after `onLoad`), after a save and after a refresh. */
export interface IOnDataLoad<TForm extends FormTypeBase> {
  onDataLoad(context: DataLoadEventContext<TForm>): unknown;
}
/** Runs before the record is saved and can cancel the save. May return a promise. */
export interface IOnSave<TForm extends FormTypeBase> {
  onSave(context: SaveEventContext<TForm>): unknown;
}
/** Runs after a save attempt. */
export interface IOnPostSave<TForm extends FormTypeBase> {
  onPostSave(context: PostSaveEventContext<TForm>): unknown;
}
export interface IOnChange<TForm extends FormTypeBase> {
  readonly onChange: FieldHandlers<TForm>;
}
export interface IOnPreSearch<TForm extends FormTypeBase> {
  readonly onPreSearch: PreSearchHandlers<TForm>;
}
export interface IOnLookupTagClick<TForm extends FormTypeBase> {
  readonly onLookupTagClick: LookupTagClickHandlers<TForm>;
}
export interface IOnOutputChange<TForm extends FormTypeBase> {
  readonly onOutputChange: OutputChangeHandlers<TForm>;
}
export interface IOnTabStateChange<TForm extends FormTypeBase> {
  readonly onTabStateChange: TabHandlers<TForm>;
}
export interface IOnSubgridLoad<TForm extends FormTypeBase> {
  readonly onSubgridLoad: SubgridHandlers<TForm>;
}
export interface IOnPreStageChange<TForm extends FormTypeBase> {
  onPreStageChange(context: StageChangeEventContext<TForm>): unknown;
}
export interface IOnStageChange<TForm extends FormTypeBase> {
  onStageChange(context: StageChangeEventContext<TForm>): unknown;
}
export interface IOnStageSelected<TForm extends FormTypeBase> {
  onStageSelected(context: StageSelectedEventContext<TForm>): unknown;
}
export interface IOnPreProcessStatusChange<TForm extends FormTypeBase> {
  onPreProcessStatusChange(context: ProcessStatusChangeEventContext<TForm>): unknown;
}
export interface IOnProcessStatusChange<TForm extends FormTypeBase> {
  onProcessStatusChange(context: ProcessStatusChangeEventContext<TForm>): unknown;
}

/** All optional handlers of a form script. */
export type FormScriptHandlers<TForm extends FormTypeBase> = Partial<
  IOnLoad<TForm> &
    IOnDataLoad<TForm> &
    IOnSave<TForm> &
    IOnPostSave<TForm> &
    IOnChange<TForm> &
    IOnPreSearch<TForm> &
    IOnLookupTagClick<TForm> &
    IOnOutputChange<TForm> &
    IOnTabStateChange<TForm> &
    IOnSubgridLoad<TForm> &
    IOnPreStageChange<TForm> &
    IOnStageChange<TForm> &
    IOnStageSelected<TForm> &
    IOnPreProcessStatusChange<TForm> &
    IOnProcessStatusChange<TForm>
>;

/**
 * The class side of a form script. `scriptName` is required: bundlers minify class names, and the
 * name appears in every log entry of the script. The runtime falls back to the class name when a
 * script without `scriptName` is passed anyway (for example from untyped code). Every script
 * declares its own `scriptName`; a subclass that does not would inherit the name of its parent.
 */
export type FormScriptClass<TForm extends FormTypeBase> = Class<IFormScript<TForm>> & {
  readonly scriptName: string;
};

/**
 * A form script: a small class with one task that implements only the handlers it needs. The loader
 * registers them; scripts never call `addOnChange`, `addOnSave` and so on themselves. Errors of a
 * handler are reported through `logger`.
 */
export type IFormScript<TForm extends FormTypeBase> = FormScriptHandlers<TForm> & {
  readonly logger: ILogger;
};

// SPDX-License-Identifier: MIT

/*
 * The client API enums (`XrmEnum.*`) are ambient const enums. With isolatedModules they cannot be
 * referenced as values, so the fake (and tests using it) need typed constants with the documented
 * numeric values. Asserting a number to the enum type is the only way to create them.
 */
/* eslint-disable @typescript-eslint/no-unsafe-enum-assignment -- see the comment above */

/** Values of `XrmEnum.FormType`. */
export const FormType = {
  Undefined: 0 as XrmEnum.FormType,
  Create: 1 as XrmEnum.FormType,
  Update: 2 as XrmEnum.FormType,
  ReadOnly: 3 as XrmEnum.FormType,
  Disabled: 4 as XrmEnum.FormType,
  QuickCreate: 5 as XrmEnum.FormType,
  BulkEdit: 6 as XrmEnum.FormType,
  ReadOptimized: 11 as XrmEnum.FormType,
} as const;

/** Values of `XrmEnum.SaveMode`. */
export const SaveMode = {
  Save: 1 as XrmEnum.SaveMode,
  SaveAndClose: 2 as XrmEnum.SaveMode,
  Deactivate: 5 as XrmEnum.SaveMode,
  Reactivate: 6 as XrmEnum.SaveMode,
  Send: 7 as XrmEnum.SaveMode,
  Disqualify: 15 as XrmEnum.SaveMode,
  Qualify: 16 as XrmEnum.SaveMode,
  Assign: 47 as XrmEnum.SaveMode,
  SaveAsCompleted: 58 as XrmEnum.SaveMode,
  SaveAndNew: 59 as XrmEnum.SaveMode,
  AutoSave: 70 as XrmEnum.SaveMode,
} as const;

/** Values of `XrmEnum.FormDataLoadState`. */
export const FormDataLoadState = {
  InitialLoad: 1 as XrmEnum.FormDataLoadState,
  Save: 2 as XrmEnum.FormDataLoadState,
  Refresh: 3 as XrmEnum.FormDataLoadState,
} as const;

/** Value of `XrmEnum.GridControlContext` reported for a subgrid on a form. */
export const GRID_CONTEXT_FORM_RELATED = 4 as XrmEnum.GridControlContext;

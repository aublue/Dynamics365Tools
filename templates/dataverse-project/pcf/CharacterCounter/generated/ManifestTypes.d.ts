/*
 * SPDX-License-Identifier: MIT
 *
 * Hand-written stand-in for the file `pac pcf` generates from ControlManifest.Input.xml. It has the same
 * names and shape as the generated one (`generated/ManifestTypes.d.ts` with `IInputs` and `IOutputs`), so
 * the control code does not change when the file is replaced by real tool output. Keep it in step with the
 * manifest: one member per `<property>`, typed by its `of-type`; `IOutputs` lists the bound properties.
 */
export interface IInputs {
  value: ComponentFramework.PropertyTypes.StringProperty;
  maxLength: ComponentFramework.PropertyTypes.WholeNumberProperty;
}
export interface IOutputs {
  value?: string;
}

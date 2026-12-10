// SPDX-License-Identifier: MIT

/** Hand-written inputs in the shape `pac pcf` generates for a manifest. */
export interface IInputs {
  text: ComponentFramework.PropertyTypes.StringProperty;
  count: ComponentFramework.PropertyTypes.WholeNumberProperty;
  amount: ComponentFramework.PropertyTypes.DecimalNumberProperty;
  enabled: ComponentFramework.PropertyTypes.TwoOptionsProperty;
  status: ComponentFramework.PropertyTypes.OptionSetProperty;
  due: ComponentFramework.PropertyTypes.DateTimeProperty;
  owner: ComponentFramework.PropertyTypes.LookupProperty;
  items: ComponentFramework.PropertyTypes.DataSet;
}

export interface IOutputs {
  text?: string;
  count?: number;
}

/** A control that records everything the platform tells it. */
export class RecordingControl implements ComponentFramework.StandardControl<IInputs, IOutputs> {
  public readonly log: string[] = [];
  public updated: string[][] = [];
  public notify: (() => void) | undefined;
  public state: unknown;
  public container: HTMLDivElement | undefined;
  public outputs: IOutputs = {};

  public init(
    _context: ComponentFramework.Context<IInputs>,
    notifyOutputChanged?: () => void,
    state?: ComponentFramework.Dictionary,
    container?: HTMLDivElement,
  ): void {
    this.log.push("init");
    this.notify = notifyOutputChanged;
    this.state = state;
    this.container = container;
  }

  public updateView(context: ComponentFramework.Context<IInputs>): void {
    this.log.push("updateView");
    this.updated.push([...context.updatedProperties]);
  }

  public getOutputs(): IOutputs {
    return this.outputs;
  }

  public destroy(): void {
    this.log.push("destroy");
  }
}

/** A control without `getOutputs`. */
export class SilentControl implements ComponentFramework.StandardControl<IInputs, IOutputs> {
  public init(): void {
    // Nothing to set up.
  }

  public updateView(): void {
    // Nothing to render.
  }

  public destroy(): void {
    // Nothing to release.
  }
}

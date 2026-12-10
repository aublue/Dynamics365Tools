// SPDX-License-Identifier: MIT
import { createContext, type ContextOptions, type FakeContext } from "./context.ts";
import { PcfFakeError } from "./errors.ts";
import { InputsBuilder } from "./inputs.ts";
import type { ModeSpec } from "./mode.ts";

/** A control class as the platform instantiates it: no constructor arguments. */
export type ControlConstructor<TInputs, TOutputs> = new () => ComponentFramework.StandardControl<
  TInputs,
  TOutputs
>;

/** Options of {@link renderControl}. */
export interface RenderOptions extends ContextOptions {
  /** Control state passed to `init`. */
  readonly state?: ComponentFramework.Dictionary;
  /** Container passed to `init`. Default: a new `div` when a DOM exists, else undefined. */
  readonly container?: HTMLDivElement;
}

/** Updated-property names the harness reports (the platform's own names for these cases). */
export const UPDATED = {
  initial: "parameters",
  layout: "layout",
  mode: "mode",
} as const;

function defaultContainer(): HTMLDivElement | undefined {
  const document = (globalThis as { document?: Document }).document;
  return document?.createElement("div");
}

function toParameters<TInputs extends object>(inputs: TInputs | InputsBuilder<TInputs>): TInputs {
  return inputs instanceof InputsBuilder ? inputs.build() : inputs;
}

/**
 * A control that has been through `init` and its first `updateView`. It simulates what the platform
 * does afterwards: input changes, resizes, mode changes, the output round trip and `destroy`.
 */
export class ControlHarness<TInputs extends object, TOutputs> {
  /** `getOutputs()` result captured at every `notifyOutputChanged` call, in order. */
  public readonly outputChanges: TOutputs[] = [];
  private views = 0;
  private isDestroyed = false;

  public constructor(
    public readonly control: ComponentFramework.StandardControl<TInputs, TOutputs>,
    public readonly context: FakeContext<TInputs>,
    public readonly container: HTMLDivElement | undefined,
  ) {}

  /** Number of `updateView` calls so far, including the first one. */
  public get viewCount(): number {
    return this.views;
  }

  /** Whether `destroy` has run. */
  public get destroyed(): boolean {
    return this.isDestroyed;
  }

  /** Number of `notifyOutputChanged` calls so far. */
  public get notifyCount(): number {
    return this.outputChanges.length;
  }

  /** @internal Called by {@link renderControl}; runs `updateView` with the given changed names. */
  public view(updated: readonly string[]): void {
    this.assertAlive();
    this.context.updatedProperties = [...updated];
    this.views += 1;
    this.control.updateView(this.context);
  }

  /**
   * Simulates the platform pushing new input values. The callback receives a builder that starts from
   * the current parameters; the properties it sets are reported in `updatedProperties`.
   */
  public updateInputs(change: (builder: InputsBuilder<TInputs>) => unknown): void {
    this.assertAlive();
    const builder = new InputsBuilder<TInputs>(this.context.parameters);
    change(builder);
    this.context.parameters = builder.build();
    this.view(builder.changedKeys);
  }

  /** Simulates a container resize: sets the allocated size and calls `updateView` (`layout`). */
  public resize(width: number, height: number): void {
    this.assertAlive();
    this.context.mode.allocatedWidth = width;
    this.context.mode.allocatedHeight = height;
    this.view([UPDATED.layout]);
  }

  /** Changes mode values (disabled, visible, label, size) and calls `updateView` (`mode`). */
  public updateMode(changes: ModeSpec): void {
    this.assertAlive();
    Object.assign(this.context.mode, changes);
    this.view([UPDATED.mode]);
  }

  /** The control's current `getOutputs()` result. */
  public getOutputs(): TOutputs {
    return this.readOutputs();
  }

  /**
   * Simulates the platform after `notifyOutputChanged`: reads the outputs, writes each into the matching
   * input property's `raw` value (dropping its display text) and calls `updateView` for those names.
   * Returns the outputs.
   */
  public commitOutputs(): TOutputs {
    const outputs = this.readOutputs();
    const values = outputs as Record<string, unknown>;
    const bound = Object.entries(this.context.parameters).filter(([name]) => name in values);
    this.updateInputs((builder) => {
      for (const [name, property] of bound) {
        const kept = Object.entries(property as object).filter(([key]) => key !== "formatted");
        (builder as InputsBuilder<Record<string, unknown>>).set(name, {
          ...Object.fromEntries(kept),
          raw: values[name],
        });
      }
    });
    return outputs;
  }

  /** Calls `destroy` once; every other action afterwards throws. */
  public destroy(): void {
    this.assertAlive();
    this.isDestroyed = true;
    this.control.destroy();
  }

  private readOutputs(): TOutputs {
    if (this.control.getOutputs === undefined) {
      throw new PcfFakeError("The control does not implement getOutputs.");
    }
    return this.control.getOutputs();
  }

  private assertAlive(): void {
    if (this.isDestroyed) {
      throw new PcfFakeError("The control has been destroyed.");
    }
  }
}

/**
 * Creates a control and runs the platform's start-up: `init`, then the first `updateView`. `inputs` is
 * the parameters object or a builder from `inputsFor<IInputs>()`.
 */
export function renderControl<TInputs extends object, TOutputs>(
  controlClass: ControlConstructor<TInputs, TOutputs>,
  inputs: TInputs | InputsBuilder<TInputs>,
  options: RenderOptions = {},
): ControlHarness<TInputs, TOutputs> {
  const context = createContext(toParameters(inputs), options);
  const control = new controlClass();
  const container = options.container ?? defaultContainer();
  const harness = new ControlHarness(control, context, container);
  control.init(
    context,
    () => {
      harness.outputChanges.push(harness.getOutputs());
    },
    options.state,
    container,
  );
  harness.view([UPDATED.initial]);
  return harness;
}

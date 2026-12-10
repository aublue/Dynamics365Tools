// SPDX-License-Identifier: MIT
import type { RecordedCall } from "./errors.ts";

/** Initial values of `context.mode`. */
export interface ModeSpec {
  readonly allocatedWidth?: number;
  readonly allocatedHeight?: number;
  readonly isControlDisabled?: boolean;
  readonly isVisible?: boolean;
  readonly label?: string;
}

/**
 * `context.mode`. Values are plain fields a test (or the harness) can change. Calls of the setter
 * methods are recorded. The platform reports -1 for a size it does not track.
 */
export class FakeMode implements ComponentFramework.Mode {
  public allocatedWidth: number;
  public allocatedHeight: number;
  public isControlDisabled: boolean;
  public isVisible: boolean;
  public label: string;
  /** States passed to `setControlState`, in order. */
  public readonly controlStates: ComponentFramework.Dictionary[] = [];
  /** Last value passed to `setFullScreen`. */
  public fullScreen = false;
  /** Last value passed to `trackContainerResize`. */
  public tracksContainerResize = false;
  private readonly log: RecordedCall[] = [];

  public constructor(spec: ModeSpec = {}) {
    this.allocatedWidth = spec.allocatedWidth ?? -1;
    this.allocatedHeight = spec.allocatedHeight ?? -1;
    this.isControlDisabled = spec.isControlDisabled ?? false;
    this.isVisible = spec.isVisible ?? true;
    this.label = spec.label ?? "";
  }

  /** All setter calls in order. */
  public get calls(): readonly RecordedCall[] {
    return [...this.log];
  }

  public setControlState(state: ComponentFramework.Dictionary): boolean {
    this.controlStates.push({ ...state });
    this.log.push({ method: "setControlState", args: [state] });
    return true;
  }

  public setFullScreen(value: boolean): void {
    this.fullScreen = value;
    this.log.push({ method: "setFullScreen", args: [value] });
  }

  public trackContainerResize(value: boolean): void {
    this.tracksContainerResize = value;
    this.log.push({ method: "trackContainerResize", args: [value] });
  }
}

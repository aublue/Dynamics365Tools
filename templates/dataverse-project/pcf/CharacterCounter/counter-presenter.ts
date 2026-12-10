// SPDX-License-Identifier: MIT
import { CounterService } from "./counter-service.ts";
import { CounterTokens } from "./tokens.ts";
import type { ICounterView } from "./counter-view.ts";

/** Input values the platform delivers on every `updateView`. */
export interface CounterInputs {
  readonly text: string | null;
  readonly limit: number | null;
  readonly disabled: boolean;
  readonly visible: boolean;
}

/** Connects the service, the view and the platform's output callback. All control logic lives here. */
export class CounterPresenter {
  static readonly inject = [
    CounterService,
    CounterTokens.View,
    CounterTokens.NotifyOutputChanged,
  ] as const;

  private text = "";
  private limit: number;
  private disabled = false;
  private visible = true;

  constructor(
    private readonly service: CounterService,
    private readonly view: ICounterView,
    private readonly notifyOutputChanged: () => void,
  ) {
    this.limit = service.limitOf(null);
    view.onInput((text) => {
      this.text = text;
      this.render();
      this.notifyOutputChanged();
    });
  }

  /** The text for `getOutputs`. */
  get value(): string {
    return this.text;
  }

  /** Takes the platform's values and redraws. Does not notify: the platform already knows them. */
  update(inputs: CounterInputs): void {
    this.text = inputs.text ?? "";
    this.limit = this.service.limitOf(inputs.limit);
    this.disabled = inputs.disabled;
    this.visible = inputs.visible;
    this.render();
  }

  destroy(): void {
    this.view.destroy();
  }

  private render(): void {
    this.view.render({
      text: this.text,
      label: this.service.inputLabel(),
      state: this.service.evaluate(this.text, this.limit),
      disabled: this.disabled,
      visible: this.visible,
    });
  }
}

// SPDX-License-Identifier: MIT
import type { CounterState } from "./counter-service.ts";

/** Everything the view needs to draw. */
export interface CounterViewModel {
  readonly text: string;
  readonly label: string;
  readonly state: CounterState;
  readonly disabled: boolean;
  readonly visible: boolean;
}

/** The control's DOM, behind an interface so the presenter is testable without one. */
export interface ICounterView {
  render(model: CounterViewModel): void;
  /** Registers the single handler called with the text after every edit. */
  onInput(handler: (text: string) => void): void;
  destroy(): void;
}

/** Text input with a status line below it. Colors and fonts come from the platform's theme. */
export class CounterView implements ICounterView {
  private readonly input: HTMLInputElement;
  private readonly status: HTMLElement;
  private handler: ((text: string) => void) | undefined;
  private readonly listener = (): void => {
    this.handler?.(this.input.value);
  };

  constructor(private readonly container: HTMLElement) {
    const document = container.ownerDocument;
    this.input = document.createElement("input");
    this.input.type = "text";
    this.status = document.createElement("div");
    this.status.setAttribute("role", "status");
    this.status.setAttribute("aria-live", "polite");
    this.input.addEventListener("input", this.listener);
    container.append(this.input, this.status);
  }

  render(model: CounterViewModel): void {
    // Only write a changed value so the caret does not jump while the user types.
    if (this.input.value !== model.text) {
      this.input.value = model.text;
    }
    this.input.disabled = model.disabled;
    this.input.setAttribute("aria-label", model.label);
    this.input.setAttribute("aria-invalid", String(model.state.level === "over"));
    this.status.textContent = model.state.message;
    this.status.dataset["level"] = model.state.level;
    this.container.hidden = !model.visible;
  }

  onInput(handler: (text: string) => void): void {
    this.handler = handler;
  }

  destroy(): void {
    this.input.removeEventListener("input", this.listener);
    this.handler = undefined;
    this.input.remove();
    this.status.remove();
  }
}

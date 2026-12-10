// SPDX-License-Identifier: MIT
import { StaticLanguageProvider, Translator, createCatalog } from "@d365tools/i18n";
import { describe, expect, it, vi } from "vitest";
import { CounterPresenter } from "../CharacterCounter/counter-presenter.ts";
import { CounterService } from "../CharacterCounter/counter-service.ts";
import type { CounterViewModel, ICounterView } from "../CharacterCounter/counter-view.ts";
import { characterCounterMessages } from "../CharacterCounter/messages.ts";

class FakeView implements ICounterView {
  readonly models: CounterViewModel[] = [];
  handler: ((text: string) => void) | undefined;
  destroyed = false;

  render(model: CounterViewModel): void {
    this.models.push(model);
  }

  onInput(handler: (text: string) => void): void {
    this.handler = handler;
  }

  destroy(): void {
    this.destroyed = true;
  }

  get last(): CounterViewModel {
    const model = this.models.at(-1);
    if (model === undefined) {
      throw new TypeError("Nothing was rendered.");
    }
    return model;
  }
}

function create() {
  const view = new FakeView();
  const notify = vi.fn();
  const service = new CounterService(
    new Translator(createCatalog(characterCounterMessages), new StaticLanguageProvider("en")),
  );
  return { view, notify, presenter: new CounterPresenter(service, view, notify) };
}

const inputs = { text: "abc", limit: 10, disabled: false, visible: true };

describe("CounterPresenter", () => {
  it("draws nothing until the platform delivers values", () => {
    const { view, presenter } = create();
    expect(view.models).toEqual([]);
    expect(presenter.value).toBe("");
  });

  it("draws the platform's values", () => {
    const { view, notify, presenter } = create();
    presenter.update({ ...inputs, disabled: true, visible: false });
    expect(view.last).toMatchObject({
      text: "abc",
      label: "Text with character counter",
      disabled: true,
      visible: false,
      state: { remaining: 7, limit: 10 },
    });
    expect(presenter.value).toBe("abc");
    expect(notify).not.toHaveBeenCalled();
  });

  it("treats a missing text as empty and a missing limit as the default", () => {
    const { view, presenter } = create();
    presenter.update({ ...inputs, text: null, limit: null });
    expect(view.last).toMatchObject({ text: "", state: { limit: 100 } });
  });

  it("redraws and notifies after an edit", () => {
    const { view, notify, presenter } = create();
    presenter.update(inputs);
    view.handler?.("abcdef");
    expect(presenter.value).toBe("abcdef");
    expect(view.last).toMatchObject({ text: "abcdef", state: { remaining: 4 } });
    expect(notify).toHaveBeenCalledOnce();
  });

  it("keeps the mode of the last update while editing", () => {
    const { view, presenter } = create();
    presenter.update({ ...inputs, disabled: true, visible: false });
    view.handler?.("x");
    expect(view.last).toMatchObject({ disabled: true, visible: false, state: { limit: 10 } });
  });

  it("uses the default limit and enabled, visible state before the first update", () => {
    const { view } = create();
    view.handler?.("x");
    expect(view.last).toMatchObject({ disabled: false, visible: true, state: { limit: 100 } });
  });

  it("destroys the view", () => {
    const { view, presenter } = create();
    presenter.destroy();
    expect(view.destroyed).toBe(true);
  });
});

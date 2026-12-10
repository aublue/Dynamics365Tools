// SPDX-License-Identifier: MIT
import { describe, expect, it, vi } from "vitest";
import { CounterView, type CounterViewModel } from "../CharacterCounter/counter-view.ts";

const model: CounterViewModel = {
  text: "abc",
  label: "Label",
  state: { length: 3, limit: 5, remaining: 2, level: "ok", message: "2 left" },
  disabled: false,
  visible: true,
};

function create() {
  const container = document.createElement("div");
  const view = new CounterView(container);
  const input = container.querySelector("input");
  const status = container.querySelector("div");
  if (input === null || status === null) {
    throw new TypeError("The view did not create its elements.");
  }
  return { container, view, input, status };
}

describe("CounterView", () => {
  it("creates a text input and a polite status line", () => {
    const { container, input, status } = create();
    expect(container.children).toHaveLength(2);
    expect(input.type).toBe("text");
    expect(status.getAttribute("role")).toBe("status");
    expect(status.getAttribute("aria-live")).toBe("polite");
  });

  it("renders the model", () => {
    const { container, view, input, status } = create();
    view.render(model);
    expect(input.value).toBe("abc");
    expect(input.disabled).toBe(false);
    expect(input.getAttribute("aria-label")).toBe("Label");
    expect(input.getAttribute("aria-invalid")).toBe("false");
    expect(status.textContent).toBe("2 left");
    expect(status.dataset["level"]).toBe("ok");
    expect(container.hidden).toBe(false);
  });

  it("renders the disabled, invalid and hidden states", () => {
    const { container, view, input, status } = create();
    view.render({
      ...model,
      disabled: true,
      visible: false,
      state: { ...model.state, level: "over", message: "1 too many" },
    });
    expect(input.disabled).toBe(true);
    expect(input.getAttribute("aria-invalid")).toBe("true");
    expect(status.dataset["level"]).toBe("over");
    expect(container.hidden).toBe(true);
  });

  it("marks only the over level as invalid", () => {
    const { view, input } = create();
    view.render({ ...model, state: { ...model.state, level: "warning" } });
    expect(input.getAttribute("aria-invalid")).toBe("false");
  });

  it("does not rewrite an unchanged value, so the caret stays", () => {
    const { view, input } = create();
    view.render(model);
    input.setSelectionRange(1, 1);
    const setter = vi.spyOn(input, "value", "set");
    view.render(model);
    expect(setter).not.toHaveBeenCalled();
    view.render({ ...model, text: "abcd" });
    expect(setter).toHaveBeenCalledExactlyOnceWith("abcd");
  });

  it("passes the typed text to the handler", () => {
    const { view, input } = create();
    const handler = vi.fn();
    view.onInput(handler);
    input.value = "xyz";
    input.dispatchEvent(new Event("input"));
    expect(handler).toHaveBeenCalledExactlyOnceWith("xyz");
  });

  it("ignores edits when no handler is registered", () => {
    const { input } = create();
    expect(() => input.dispatchEvent(new Event("input"))).not.toThrow();
  });

  it("removes its elements and stops calling the handler on destroy", () => {
    const { container, view, input } = create();
    const handler = vi.fn();
    view.onInput(handler);
    view.destroy();
    expect(container.children).toHaveLength(0);
    input.dispatchEvent(new Event("input"));
    expect(handler).not.toHaveBeenCalled();
  });
});

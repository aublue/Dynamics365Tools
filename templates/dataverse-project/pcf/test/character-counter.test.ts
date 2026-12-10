// SPDX-License-Identifier: MIT
import { inputsFor, renderControl } from "@d365tools/pcf-fake";
import { describe, expect, it } from "vitest";
import type { IInputs, IOutputs } from "../CharacterCounter/generated/ManifestTypes.d.ts";
import { CharacterCounter } from "../CharacterCounter/index.ts";

function render(text: string | null, maxLength: number | null, languageId = 1033) {
  return renderControl<IInputs, IOutputs>(
    CharacterCounter,
    inputsFor<IInputs>().singleLine("value", text).wholeNumber("maxLength", maxLength),
    { userSettings: { languageId } },
  );
}

function parts(container: HTMLDivElement | undefined): {
  input: HTMLInputElement;
  status: HTMLElement;
} {
  const input = container?.querySelector("input");
  const status = container?.querySelector("[role=status]");
  if (!input || !(status instanceof HTMLElement)) {
    throw new TypeError("The control did not render its elements.");
  }
  return { input, status };
}

function type(input: HTMLInputElement, text: string): void {
  input.value = text;
  input.dispatchEvent(new Event("input"));
}

describe("CharacterCounter", () => {
  it("shows the text and the remaining characters after start-up", () => {
    const harness = render("hello", 10);
    const { input, status } = parts(harness.container);
    expect(input.value).toBe("hello");
    expect(status.textContent).toBe("5 characters left");
    expect(status.dataset["level"]).toBe("ok");
    expect(harness.notifyCount).toBe(0);
  });

  it("falls back to the default limit and an empty text", () => {
    const { status, input } = parts(render(null, null).container);
    expect(input.value).toBe("");
    expect(status.textContent).toBe("100 characters left");
  });

  it("writes typed text to the output and tells the platform", () => {
    const harness = render("", 5);
    const { input, status } = parts(harness.container);
    type(input, "abcde!");
    expect(harness.outputChanges).toEqual([{ value: "abcde!" }]);
    expect(status.textContent).toBe("1 characters too many");
    expect(status.dataset["level"]).toBe("over");
    expect(input.getAttribute("aria-invalid")).toBe("true");
  });

  it("feeds committed outputs back as the new value", () => {
    const harness = render("", 10);
    type(parts(harness.container).input, "abc");
    expect(harness.commitOutputs()).toEqual({ value: "abc" });
    expect(harness.context.parameters.value.raw).toBe("abc");
    expect(parts(harness.container).status.textContent).toBe("7 characters left");
  });

  it("reacts to input changes of the platform without notifying", () => {
    const harness = render("a", 10);
    harness.updateInputs((builder) =>
      builder.singleLine("value", "abcdefghi").wholeNumber("maxLength", 10),
    );
    const { status } = parts(harness.container);
    expect(status.textContent).toBe("1 characters left");
    expect(status.dataset["level"]).toBe("warning");
    expect(harness.notifyCount).toBe(0);
  });

  it("disables the input and hides the container with the platform mode", () => {
    const harness = render("a", 10);
    const { input } = parts(harness.container);
    harness.updateMode({ isControlDisabled: true, isVisible: false });
    expect(input.disabled).toBe(true);
    expect(harness.container?.hidden).toBe(true);
    harness.updateMode({ isControlDisabled: false, isVisible: true });
    expect(input.disabled).toBe(false);
    expect(harness.container?.hidden).toBe(false);
  });

  it("speaks the language of the user", () => {
    const harness = render("a", 10, 1031);
    expect(parts(harness.container).status.textContent).toBe("Noch 9 Zeichen frei");
    expect(parts(harness.container).input.getAttribute("aria-label")).toBe(
      "Text mit Zeichenzähler",
    );
  });

  it("removes its elements and stops reacting on destroy", () => {
    const harness = render("a", 10);
    const { input } = parts(harness.container);
    harness.destroy();
    expect(harness.container?.children).toHaveLength(0);
    type(input, "zzz");
    expect(harness.notifyCount).toBe(0);
  });

  it("returns an empty value before it was started and after it was destroyed", () => {
    expect(new CharacterCounter().getOutputs()).toEqual({ value: "" });
    const control = new CharacterCounter();
    expect(() => {
      control.destroy();
    }).not.toThrow();
  });

  it("does nothing on updateView before init", () => {
    const harness = render("a", 10);
    const control = new CharacterCounter();
    expect(() => {
      control.updateView(harness.context);
    }).not.toThrow();
  });

  it("fails with an error code when the platform gives no container or callback", () => {
    const harness = render("a", 10);
    const control = new CharacterCounter();
    expect(() => {
      control.init(harness.context, () => undefined);
    }).toThrow("characterCounter.hostMissing");
    expect(() => {
      control.init(harness.context, undefined, undefined, document.createElement("div"));
    }).toThrow("characterCounter.hostMissing");
  });
});

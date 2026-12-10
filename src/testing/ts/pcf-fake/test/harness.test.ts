// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { PcfFakeError, UPDATED, inputsFor, renderControl } from "../src/index.ts";
import { RecordingControl, SilentControl, type IInputs, type IOutputs } from "./fixtures.ts";

function render(container?: HTMLDivElement) {
  return renderControl<IInputs, IOutputs>(
    RecordingControl,
    inputsFor<IInputs>().singleLine("text", "abc").wholeNumber("count", 1),
    container === undefined ? { state: { s: 1 } } : { state: { s: 1 }, container },
  );
}

function recording(harness: ReturnType<typeof render>): RecordingControl {
  const { control } = harness;
  if (!(control instanceof RecordingControl)) {
    throw new TypeError("Unexpected control.");
  }
  return control;
}

describe("renderControl", () => {
  it("runs init and then the first updateView", () => {
    const harness = render();
    const control = recording(harness);
    expect(control.log).toEqual(["init", "updateView"]);
    expect(control.updated).toEqual([["parameters"]]);
    expect(control.state).toEqual({ s: 1 });
    expect(harness.viewCount).toBe(1);
    expect(harness.destroyed).toBe(false);
    expect(harness.notifyCount).toBe(0);
    expect(harness.context.parameters.text.raw).toBe("abc");
    expect(UPDATED.initial).toBe("parameters");
  });

  it("accepts a ready parameters object as well as a builder", () => {
    const parameters = inputsFor<IInputs>().singleLine("text", "x").build();
    const harness = renderControl<IInputs, IOutputs>(RecordingControl, parameters);
    expect(harness.context.parameters).toBe(parameters);
  });

  it("passes the given container, or creates none without a DOM", () => {
    const container = { id: "c" } as unknown as HTMLDivElement;
    expect(render(container).container).toBe(container);
    expect(recording(render(container)).container).toBe(container);
    expect(render().container).toBeUndefined();
  });

  it("creates a div as the container when a DOM exists", () => {
    const created = { tag: "div" };
    const fakeDocument = {
      createElement: (tag: string) => {
        expect(tag).toBe("div");
        return created;
      },
    };
    Object.defineProperty(globalThis, "document", { value: fakeDocument, configurable: true });
    try {
      expect(render().container).toBe(created);
    } finally {
      Reflect.deleteProperty(globalThis, "document");
    }
  });

  it("applies the context options", () => {
    const harness = renderControl<IInputs, IOutputs>(RecordingControl, inputsFor<IInputs>(), {
      mode: { isControlDisabled: true },
      strings: { a: "A" },
    });
    expect(harness.context.mode.isControlDisabled).toBe(true);
    expect(harness.context.resources.getString("a")).toBe("A");
  });
});

describe("notifyOutputChanged", () => {
  it("captures the outputs at the time of each notification", () => {
    const harness = render();
    const control = recording(harness);
    control.outputs = { text: "one" };
    control.notify?.();
    control.outputs = { text: "two" };
    control.notify?.();
    expect(harness.outputChanges).toEqual([{ text: "one" }, { text: "two" }]);
    expect(harness.notifyCount).toBe(2);
    expect(harness.getOutputs()).toEqual({ text: "two" });
  });

  it("allows a notification during init", () => {
    class EagerControl extends RecordingControl {
      public override init(
        context: ComponentFramework.Context<IInputs>,
        notify?: () => void,
      ): void {
        this.outputs = { count: 7 };
        notify?.();
      }
    }
    const harness = renderControl<IInputs, IOutputs>(EagerControl, inputsFor<IInputs>());
    expect(harness.outputChanges).toEqual([{ count: 7 }]);
  });

  it("fails when the control has no getOutputs", () => {
    const harness = renderControl<IInputs, IOutputs>(SilentControl, inputsFor<IInputs>());
    expect(() => harness.getOutputs()).toThrow(
      new PcfFakeError("The control does not implement getOutputs."),
    );
    expect(() => harness.commitOutputs()).toThrow(PcfFakeError);
  });
});

describe("simulated platform changes", () => {
  it("updateInputs applies changes, keeps the other inputs and reports the changed names", () => {
    const harness = render();
    harness.updateInputs((builder) => builder.singleLine("text", "new").wholeNumber("count", 9));
    harness.updateInputs((builder) => builder.singleLine("text", "newer"));
    const control = recording(harness);
    expect(control.updated).toEqual([["parameters"], ["text", "count"], ["text"]]);
    expect(harness.context.parameters.text.raw).toBe("newer");
    expect(harness.context.parameters.count.raw).toBe(9);
    expect(harness.viewCount).toBe(3);
    expect(harness.context.updatedProperties).toEqual(["text"]);
  });

  it("resize sets the allocated size and reports layout", () => {
    const harness = render();
    harness.resize(320, 200);
    expect(harness.context.mode).toMatchObject({ allocatedWidth: 320, allocatedHeight: 200 });
    expect(recording(harness).updated.at(-1)).toEqual(["layout"]);
    expect(UPDATED.layout).toBe("layout");
  });

  it("updateMode changes mode values and reports mode", () => {
    const harness = render();
    harness.updateMode({ isControlDisabled: true, isVisible: false });
    expect(harness.context.mode).toMatchObject({ isControlDisabled: true, isVisible: false });
    expect(recording(harness).updated.at(-1)).toEqual(["mode"]);
    expect(UPDATED.mode).toBe("mode");
  });

  it("commitOutputs writes bound outputs back into the inputs and renders", () => {
    const harness = render();
    harness.updateInputs((builder) =>
      builder.singleLine("text", "abc", { formatted: "ABC", errorMessage: "keep" }),
    );
    const control = recording(harness);
    control.outputs = { text: "typed", count: 42 };
    const outputs = harness.commitOutputs();
    expect(outputs).toEqual({ text: "typed", count: 42 });
    expect(harness.context.parameters.text).toEqual({
      type: "SingleLine.Text",
      raw: "typed",
      error: false,
      errorMessage: "keep",
    });
    expect(harness.context.parameters.count.raw).toBe(42);
    expect(control.updated.at(-1)).toEqual(["text", "count"]);
  });

  it("commitOutputs leaves inputs without an output alone", () => {
    const harness = render();
    const control = recording(harness);
    control.outputs = { text: "typed" };
    harness.commitOutputs();
    expect(harness.context.parameters.count.raw).toBe(1);
    expect(control.updated.at(-1)).toEqual(["text"]);
  });

  it("commitOutputs ignores outputs that no input is bound to", () => {
    const harness = renderControl<IInputs, IOutputs>(
      RecordingControl,
      inputsFor<IInputs>().singleLine("text", "a"),
    );
    const control = recording(harness);
    control.outputs = { text: "b", count: 1 };
    harness.commitOutputs();
    expect(harness.context.parameters).not.toHaveProperty("count");
    expect(control.updated.at(-1)).toEqual(["text"]);
  });
});

describe("destroy", () => {
  it("calls destroy once and rejects every later action", () => {
    const harness = render();
    harness.destroy();
    expect(harness.destroyed).toBe(true);
    expect(recording(harness).log).toEqual(["init", "updateView", "destroy"]);
    const message = new PcfFakeError("The control has been destroyed.");
    expect(() => {
      harness.destroy();
    }).toThrow(message);
    let called = false;
    expect(() => {
      harness.updateInputs((builder) => {
        called = true;
        return builder.singleLine("text", "late");
      });
    }).toThrow(message);
    expect(called).toBe(false);
    expect(harness.context.parameters.text.raw).toBe("abc");
    expect(() => {
      harness.resize(1, 1);
    }).toThrow(message);
    expect(harness.context.mode.allocatedWidth).toBe(-1);
    expect(() => {
      harness.updateMode({ isControlDisabled: true });
    }).toThrow(message);
    expect(harness.context.mode.isControlDisabled).toBe(false);
    expect(() => {
      harness.view([]);
    }).toThrow(message);
    expect(recording(harness).log).toEqual(["init", "updateView", "destroy"]);
  });
});

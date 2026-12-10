// SPDX-License-Identifier: MIT
import { inputsFor, renderControl } from "@d365tools/pcf-fake";
import { describe, expect, it } from "vitest";
import type { IInputs, IOutputs } from "../%%Name%%/generated/ManifestTypes.d.ts";
import { %%Name%% } from "../%%Name%%/index.ts";

function render(text: string | null, languageId = 1033) {
  return renderControl<IInputs, IOutputs>(%%Name%%, inputsFor<IInputs>().singleLine("value", text), {
    userSettings: { languageId },
  });
}

describe("%%Name%%", () => {
  it("shows the length of the text in the language of the user", () => {
    expect(render("hello").container?.textContent).toBe("The text has 5 characters");
    expect(render("hallo", 1031).container?.textContent).toBe("Der Text hat 5 Zeichen");
  });

  it("treats an empty value as an empty text", () => {
    expect(render(null).container?.textContent).toBe("The text has 0 characters");
  });
});

// SPDX-License-Identifier: MIT
import { createFormContext } from "@d365tools/xrm-fake";
import { afterEach, describe, expect, it, vi } from "vitest";
import { onLoad } from "../forms/%%Table%%/%%Form%%.entry.ts";

describe("%%Name%%Script", () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it("loads with the form without errors", async () => {
    // The loader logs failing handlers as errors, so no error means every handler ran cleanly.
    const errors = vi.spyOn(console, "error").mockImplementation(() => undefined);
    const form = createFormContext({ entityName: "%%Table%%", attributes: {} });

    await form.triggerLoad({ handlers: [onLoad] });

    expect(errors).not.toHaveBeenCalled();
  });
});

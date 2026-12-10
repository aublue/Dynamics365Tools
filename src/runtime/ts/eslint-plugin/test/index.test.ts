// SPDX-License-Identifier: MIT
import { Linter } from "eslint";
import { describe, expect, it } from "vitest";
import plugin, { recommended, rules } from "../src/index.ts";

describe("plug-in", () => {
  it("exposes the four rules", () => {
    expect(Object.keys(rules).sort()).toEqual([
      "no-parent-dom",
      "no-string-attribute-access",
      "no-sync-xhr",
      "no-xrm-page",
    ]);
    expect(plugin.rules).toBe(rules);
    expect(plugin.meta?.name).toBe("@d365tools/eslint-plugin");
  });

  it("enables every rule as an error in the recommended config", () => {
    expect(recommended.rules).toEqual({
      "@d365tools/no-parent-dom": "error",
      "@d365tools/no-string-attribute-access": "error",
      "@d365tools/no-sync-xhr": "error",
      "@d365tools/no-xrm-page": "error",
    });
    expect(recommended.plugins).toEqual({ "@d365tools": plugin });
  });

  it("reports violations when the recommended config is used", () => {
    const linter = new Linter();
    const messages = linter.verify("Xrm.Page.getAttribute('a'); window.top;", [recommended]);

    expect(messages.map((message) => message.ruleId).sort()).toEqual([
      "@d365tools/no-parent-dom",
      "@d365tools/no-string-attribute-access",
      "@d365tools/no-xrm-page",
    ]);
    expect(messages.every((message) => message.severity === 2)).toBe(true);
  });
});

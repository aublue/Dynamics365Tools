// SPDX-License-Identifier: MIT
import { LoggerToken } from "@d365tools/logging";
import { describe, expect, it } from "vitest";
import { Tokens } from "../src/index.ts";

describe("Tokens", () => {
  it("shares the logger token with the logging package, so PCF and form scripts use one registration", () => {
    expect(Tokens.Logger).toBe(LoggerToken);
  });
});

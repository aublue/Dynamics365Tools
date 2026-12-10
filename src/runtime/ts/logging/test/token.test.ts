// SPDX-License-Identifier: MIT
import { createContainer } from "@d365tools/di";
import { describe, expect, it } from "vitest";
import { BufferingLogger, LoggerToken } from "../src/index.ts";

describe("LoggerToken", () => {
  it("resolves the registered logger", () => {
    const logger = new BufferingLogger();
    expect(createContainer().useValue(LoggerToken, logger).resolve(LoggerToken)).toBe(logger);
  });
});

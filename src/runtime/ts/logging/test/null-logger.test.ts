// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import type { ILogger } from "../src/index.ts";
import { NullLogger } from "../src/index.ts";

describe("NullLogger", () => {
  it("accepts every call without throwing", () => {
    const logger: ILogger = new NullLogger();

    expect(() => {
      logger.debug("d");
      logger.info("i");
      logger.warn("w", { a: 1 });
      logger.error("e");
    }).not.toThrow();
  });
});

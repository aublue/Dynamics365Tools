// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { BufferingLogger } from "../src/index.ts";

describe("BufferingLogger", () => {
  it("records entries of every level in order", () => {
    const logger = new BufferingLogger();

    logger.debug("d");
    logger.info("i");
    logger.warn("w");
    logger.error("e");

    expect(logger.entries.map((entry) => [entry.level, entry.message])).toEqual([
      ["debug", "d"],
      ["info", "i"],
      ["warn", "w"],
      ["error", "e"],
    ]);
  });

  it("keeps the context when one is given and omits it otherwise", () => {
    const logger = new BufferingLogger();

    logger.info("with", { id: 1 });
    logger.info("without");

    expect(logger.entries).toStrictEqual([
      { level: "info", message: "with", context: { id: 1 } },
      { level: "info", message: "without" },
    ]);
  });

  it("clears all entries", () => {
    const logger = new BufferingLogger();
    logger.info("x");

    logger.clear();

    expect(logger.entries).toHaveLength(0);
  });
});

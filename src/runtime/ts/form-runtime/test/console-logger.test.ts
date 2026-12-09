// SPDX-License-Identifier: MIT
import { BufferingLogger, type LogLevel } from "@d365tools/logging";
import { afterEach, describe, expect, it, vi } from "vitest";
import {
  ConsoleLogger,
  DEFAULT_LOG_LEVEL,
  LOG_LEVEL_FLAG,
  createFormEntry,
  parseLogLevel,
  readLogLevel,
  type ConsoleSink,
  type IOnLoad,
} from "../src/index.ts";
import { accountForm, named, type AccountMainFormContext } from "./fixtures.ts";

function recordingSink(): { sink: ConsoleSink; lines: unknown[][] } {
  const lines: unknown[][] = [];
  const write =
    (level: LogLevel) =>
    (...args: unknown[]): void => {
      lines.push([level, ...args]);
    };
  return {
    lines,
    sink: {
      debug: write("debug"),
      info: write("info"),
      warn: write("warn"),
      error: write("error"),
    },
  };
}

function logAll(logger: ConsoleLogger): void {
  logger.debug("d");
  logger.info("i");
  logger.warn("w");
  logger.error("e", { key: "value" });
}

describe("parseLogLevel", () => {
  it("defaults to warn", () => {
    expect(DEFAULT_LOG_LEVEL).toBe("warn");
    expect(parseLogLevel(undefined)).toBe("warn");
    expect(parseLogLevel(null)).toBe("warn");
    expect(parseLogLevel("")).toBe("warn");
    expect(parseLogLevel("verbose")).toBe("warn");
  });

  it.each(["debug", "info", "warn", "error"] as const)("accepts %s", (level) => {
    expect(parseLogLevel(level)).toBe(level);
    expect(parseLogLevel(`  ${level.toUpperCase()} `)).toBe(level);
  });
});

describe("readLogLevel", () => {
  const storage = (value: string | null): { getItem(key: string): string | null } => ({
    getItem: (key) => (key === LOG_LEVEL_FLAG ? value : "error"),
  });

  it("uses the flag name d365tools.log", () => {
    expect(LOG_LEVEL_FLAG).toBe("d365tools.log");
  });

  it("reads the query string parameter", () => {
    expect(readLogLevel({ location: { search: "?appid=1&d365tools.log=debug" } })).toBe("debug");
  });

  it("prefers the query string over the stored setting", () => {
    const source = { location: { search: "?d365tools.log=info" }, localStorage: storage("debug") };

    expect(readLogLevel(source)).toBe("info");
  });

  it("falls back to the stored setting", () => {
    expect(readLogLevel({ location: { search: "?appid=1" }, localStorage: storage("debug") })).toBe(
      "debug",
    );
    expect(readLogLevel({ localStorage: storage("error") })).toBe("error");
    expect(readLogLevel({ localStorage: storage(null) })).toBe("warn");
  });

  it("stays at the default when storage access is blocked or nothing is set", () => {
    const blocked = {
      getItem: (): string => {
        throw new Error("SecurityError");
      },
    };

    expect(readLogLevel({ localStorage: blocked })).toBe("warn");
    expect(readLogLevel({})).toBe("warn");
    expect(readLogLevel()).toBe("warn");
  });
});

describe("ConsoleLogger", () => {
  afterEach(() => {
    vi.restoreAllMocks();
    vi.unstubAllGlobals();
  });

  it("writes warnings and errors by default, with prefix and context", () => {
    const { sink, lines } = recordingSink();

    logAll(new ConsoleLogger(undefined, sink));

    expect(lines).toEqual([
      ["warn", "[d365tools] w"],
      ["error", "[d365tools] e", { key: "value" }],
    ]);
  });

  it.each([
    ["debug", ["debug", "info", "warn", "error"]],
    ["info", ["info", "warn", "error"]],
    ["warn", ["warn", "error"]],
    ["error", ["error"]],
  ] as const)("at level %s writes %j", (level, expected) => {
    const { sink, lines } = recordingSink();

    logAll(new ConsoleLogger(level, sink));

    expect(lines.map((line) => line[0])).toEqual(expected);
  });

  it("writes to the console unless another sink is given", () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);

    new ConsoleLogger().warn("careful");

    expect(warn.mock.calls).toEqual([["[d365tools] careful"]]);
  });

  it("is the logger of an entry without a configured logger, at the flagged level", () => {
    class Noisy implements IOnLoad<AccountMainFormContext> {
      readonly logger = new BufferingLogger();

      onLoad(): void {
        this.logger.debug("loaded");
      }
    }
    const debug = vi.spyOn(console, "debug").mockImplementation(() => undefined);
    vi.stubGlobal("location", { search: "?d365tools.log=debug" });
    const onLoad = createFormEntry<AccountMainFormContext>({
      scripts: named([Noisy]),
      createCorrelationId: () => "load-7",
    });

    void accountForm().triggerLoad({ handlers: [onLoad] });

    expect(debug.mock.calls).toEqual([
      ["[d365tools] formRuntime.order", { correlationId: "load-7", scripts: ["Noisy"] }],
    ]);
  });
});

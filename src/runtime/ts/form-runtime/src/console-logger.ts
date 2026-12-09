// SPDX-License-Identifier: MIT
import type { ILogger, LogContext, LogLevel } from "@d365tools/logging";

const LEVELS: readonly LogLevel[] = ["debug", "info", "warn", "error"];

/** Level used when no flag is set. */
export const DEFAULT_LOG_LEVEL: LogLevel = "warn";

/** Name of the query string parameter and of the local storage item that set the log level. */
export const LOG_LEVEL_FLAG = "d365tools.log";

/** Prefix of every console line, to tell the entries from platform output. */
export const LOG_PREFIX = "[d365tools]";

/** Parses a level name (any case); anything else yields the default level. */
export function parseLogLevel(value: string | null | undefined): LogLevel {
  const name = value?.trim().toLowerCase();
  return LEVELS.find((level) => level === name) ?? DEFAULT_LOG_LEVEL;
}

/** The parts of the browser window the log level is read from. */
export interface LogLevelSource {
  readonly location?: { readonly search: string };
  readonly localStorage?: { getItem(key: string): string | null };
}

/**
 * Reads the log level: the query string parameter `d365tools.log` wins over the local storage
 * item of the same name; without either the level is `warn`.
 */
export function readLogLevel(source: LogLevelSource = globalThis): LogLevel {
  let stored: string | null | undefined;
  try {
    // Stryker disable next-line OptionalChaining: equivalent, without a storage the access throws and the catch leaves the same undefined
    stored = source.localStorage?.getItem(LOG_LEVEL_FLAG);
  } catch {
    // Storage access can be blocked by browser settings; the stored setting is then ignored.
  }
  const query = new URLSearchParams(source.location?.search);
  return parseLogLevel(query.get(LOG_LEVEL_FLAG) ?? stored);
}

/** The console methods the logger writes to. */
export type ConsoleSink = Pick<Console, LogLevel>;

/** Writes entries at or above its level to the browser console. */
export class ConsoleLogger implements ILogger {
  private readonly level: LogLevel;
  private readonly sink: ConsoleSink;

  // The one place that hands log entries to the console; all other code logs through ILogger.
  constructor(level: LogLevel = DEFAULT_LOG_LEVEL, sink: ConsoleSink = console) {
    this.level = level;
    this.sink = sink;
  }

  debug(message: string, context?: LogContext): void {
    this.write("debug", message, context);
  }

  info(message: string, context?: LogContext): void {
    this.write("info", message, context);
  }

  warn(message: string, context?: LogContext): void {
    this.write("warn", message, context);
  }

  error(message: string, context?: LogContext): void {
    this.write("error", message, context);
  }

  private write(level: LogLevel, message: string, context: LogContext | undefined): void {
    if (LEVELS.indexOf(level) < LEVELS.indexOf(this.level)) {
      return;
    }
    const text = `${LOG_PREFIX} ${message}`;
    if (context === undefined) {
      this.sink[level](text);
    } else {
      this.sink[level](text, context);
    }
  }
}

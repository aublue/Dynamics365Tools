// SPDX-License-Identifier: MIT
import type { ILogger, LogContext, LogEntry, LogLevel } from "./logger.ts";

/** Logger that keeps all entries in memory, e.g. for tests or deferred output. */
export class BufferingLogger implements ILogger {
  private readonly buffer: LogEntry[] = [];

  /** Entries in the order they were logged. */
  public get entries(): readonly LogEntry[] {
    return this.buffer;
  }

  public debug(message: string, context?: LogContext): void {
    this.add("debug", message, context);
  }

  public info(message: string, context?: LogContext): void {
    this.add("info", message, context);
  }

  public warn(message: string, context?: LogContext): void {
    this.add("warn", message, context);
  }

  public error(message: string, context?: LogContext): void {
    this.add("error", message, context);
  }

  /** Removes all recorded entries. */
  public clear(): void {
    this.buffer.length = 0;
  }

  private add(level: LogLevel, message: string, context: LogContext | undefined): void {
    this.buffer.push(context === undefined ? { level, message } : { level, message, context });
  }
}

// SPDX-License-Identifier: MIT

/** Severity of a log entry. */
export type LogLevel = "debug" | "info" | "warn" | "error";

/** Structured data attached to a log entry. */
export type LogContext = Readonly<Record<string, unknown>>;

/** A single recorded log entry. */
export interface LogEntry {
  readonly level: LogLevel;
  readonly message: string;
  readonly context?: LogContext;
}

/** Logger abstraction. Code never writes to the console directly; it receives an ILogger. */
export interface ILogger {
  debug(message: string, context?: LogContext): void;
  info(message: string, context?: LogContext): void;
  warn(message: string, context?: LogContext): void;
  error(message: string, context?: LogContext): void;
}

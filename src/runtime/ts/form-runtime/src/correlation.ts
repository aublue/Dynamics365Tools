// SPDX-License-Identifier: MIT
import type { ILogger, LogContext } from "@d365tools/logging";

/** Name of the log context property that carries the correlation id. */
export const CORRELATION_ID_KEY = "correlationId";

/** A new correlation id for one form load. */
export function createCorrelationId(): string {
  return globalThis.crypto.randomUUID();
}

/** Logger that adds `properties` to the context of every entry; entry properties win. */
class ContextLogger implements ILogger {
  public constructor(
    private readonly inner: ILogger,
    private readonly properties: LogContext,
  ) {}

  public debug(message: string, context?: LogContext): void {
    this.inner.debug(message, this.merge(context));
  }

  public info(message: string, context?: LogContext): void {
    this.inner.info(message, this.merge(context));
  }

  public warn(message: string, context?: LogContext): void {
    this.inner.warn(message, this.merge(context));
  }

  public error(message: string, context?: LogContext): void {
    this.inner.error(message, this.merge(context));
  }

  private merge(context: LogContext | undefined): LogContext {
    return { ...this.properties, ...context };
  }
}

/** Wraps a logger so that every entry carries the correlation id of the form load. */
export function withCorrelationId(logger: ILogger, correlationId: string): ILogger {
  return new ContextLogger(logger, { [CORRELATION_ID_KEY]: correlationId });
}

// SPDX-License-Identifier: MIT
import type { ILogger } from "./logger.ts";

/** Logger that discards every entry. */
export class NullLogger implements ILogger {
  public debug(): void {
    // Intentionally empty.
  }

  public info(): void {
    // Intentionally empty.
  }

  public warn(): void {
    // Intentionally empty.
  }

  public error(): void {
    // Intentionally empty.
  }
}

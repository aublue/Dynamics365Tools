// SPDX-License-Identifier: MIT
import { unsupported } from "./errors.ts";

/** Default number of fraction digits of decimal and currency values. */
export const DEFAULT_PRECISION = 2;

/**
 * `context.formatting`, a deterministic subset built on `Intl`. Numbers use the locale given to the
 * constructor (default `en-US`); dates are formatted in UTC. Currency is `<sign><symbol><number>`
 * with the symbol `$` unless given. Members outside this subset throw.
 */
export class FakeFormatting implements ComponentFramework.Formatting {
  public constructor(private readonly locale = "en-US") {}

  public formatInteger(value: number): string {
    return new Intl.NumberFormat(this.locale, { maximumFractionDigits: 0 }).format(value);
  }

  public formatDecimal(value: number, precision = DEFAULT_PRECISION): string {
    return new Intl.NumberFormat(this.locale, {
      minimumFractionDigits: precision,
      maximumFractionDigits: precision,
    }).format(value);
  }

  public formatCurrency(value: number, precision = DEFAULT_PRECISION, symbol = "$"): string {
    const sign = value < 0 ? "-" : "";
    return `${sign}${symbol}${this.formatDecimal(Math.abs(value), precision)}`;
  }

  public formatDateShort(value: Date, includeTime?: boolean): string {
    return new Intl.DateTimeFormat(this.locale, {
      timeZone: "UTC",
      dateStyle: "short",
      ...(includeTime === true ? { timeStyle: "short" as const } : {}),
    }).format(value);
  }

  public formatDateLong(value: Date): string {
    return new Intl.DateTimeFormat(this.locale, { timeZone: "UTC", dateStyle: "long" }).format(
      value,
    );
  }

  public formatDateYearMonth(value: Date): string {
    return new Intl.DateTimeFormat(this.locale, {
      timeZone: "UTC",
      year: "numeric",
      month: "long",
    }).format(value);
  }

  public formatDateAsFilterStringInUTC(): string {
    return unsupported("formatting.formatDateAsFilterStringInUTC");
  }

  public formatDateLongAbbreviated(): string {
    return unsupported("formatting.formatDateLongAbbreviated");
  }

  public formatLanguage(): string {
    return unsupported("formatting.formatLanguage");
  }

  public formatTime(): string {
    return unsupported("formatting.formatTime");
  }

  public getWeekOfYear(): number {
    return unsupported("formatting.getWeekOfYear");
  }
}

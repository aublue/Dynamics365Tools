// SPDX-License-Identifier: MIT

/** Business rule for the credit limit of an account. Plain logic, easy to unit test. */
export class CreditPolicy {
  static readonly maxCreditLimit = 1_000_000;

  /** The limit to store: negative values become 0, values above the maximum are capped. */
  clamp(requested: number): number {
    return Math.min(Math.max(requested, 0), CreditPolicy.maxCreditLimit);
  }
}

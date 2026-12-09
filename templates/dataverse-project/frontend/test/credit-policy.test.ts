// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { CreditPolicy } from "../services/CreditPolicy.ts";

describe("CreditPolicy", () => {
  const policy = new CreditPolicy();

  it.each([
    [0, 0],
    [1, 1],
    [CreditPolicy.maxCreditLimit, CreditPolicy.maxCreditLimit],
    [CreditPolicy.maxCreditLimit + 1, CreditPolicy.maxCreditLimit],
    [-1, 0],
  ])("clamps %d to %d", (requested, expected) => {
    expect(policy.clamp(requested)).toBe(expected);
  });
});

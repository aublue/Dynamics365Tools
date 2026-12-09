// SPDX-License-Identifier: AGPL-3.0-only
const messages: Record<string, string> = {
  gen: "gen: no generators configured yet.",
  "gen:check": "gen:check: no generators configured yet.",
  "mutate:changed": "mutate:changed: skipped, will be enabled after the Stryker spikes.",
};

const name = process.argv[2] ?? "";
process.stdout.write(`${messages[name] ?? `${name}: unknown placeholder`}\n`);

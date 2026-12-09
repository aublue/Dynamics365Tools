// SPDX-License-Identifier: AGPL-3.0-only
// Simulated compiled output of a TypeScript validation package (ES2022, script, no modules).
"use strict";

const IBAN_LENGTHS = { DE: 22, AT: 20, CH: 21, NL: 18, FR: 27, GB: 22 };

function error(key, params) {
  return { key, params: params ?? {} };
}

function result(errors) {
  return { valid: errors.length === 0, errors };
}

function mod97(digits) {
  let rest = 0;
  for (let i = 0; i < digits.length; i += 7) {
    rest = Number(String(rest) + digits.slice(i, i + 7)) % 97;
  }
  return rest;
}

function validateIban(value) {
  const iban = String(value ?? "").replace(/\s+/g, "").toUpperCase();
  if (iban.length === 0) {
    return result([error("validation.required", { field: "iban" })]);
  }
  if (!/^[A-Z]{2}\d{2}[A-Z0-9]+$/.test(iban)) {
    return result([error("validation.iban.format")]);
  }
  const expected = IBAN_LENGTHS[iban.slice(0, 2)];
  if (expected !== undefined && expected !== iban.length) {
    return result([error("validation.iban.length", { expected, actual: iban.length })]);
  }
  const rearranged = iban.slice(4) + iban.slice(0, 4);
  const digits = rearranged.replace(/[A-Z]/g, (c) => String(c.charCodeAt(0) - 55));
  return mod97(digits) === 1 ? result([]) : result([error("validation.iban.checksum")]);
}

function validateAccount(account) {
  const errors = [];
  const name = account?.name;
  if (typeof name !== "string" || name.trim().length === 0) {
    errors.push(error("validation.required", { field: "name" }));
  } else if (name.length > 100) {
    errors.push(error("validation.maxLength", { field: "name", max: 100 }));
  }
  const email = account?.email;
  if (email !== undefined && email !== null && !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email)) {
    errors.push(error("validation.email.format"));
  }
  const balance = account?.balance;
  if (balance !== undefined && (typeof balance !== "number" || balance < 0)) {
    errors.push(error("validation.balance.negative"));
  }
  errors.push(...validateIban(account?.iban).errors);
  return result(errors);
}

// Single entry point used by the host: JSON string in, JSON string out.
function __invoke(functionName, jsonArgument) {
  const functions = { validateIban, validateAccount };
  const fn = functions[functionName];
  if (typeof fn !== "function") {
    throw new Error("unknown function " + functionName);
  }
  return JSON.stringify(fn(JSON.parse(jsonArgument)));
}

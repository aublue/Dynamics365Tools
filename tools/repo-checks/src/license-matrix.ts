// SPDX-License-Identifier: AGPL-3.0-only
import { readFile } from "node:fs/promises";
import { join } from "node:path";
import { parse } from "yaml";

export const AREAS = ["mit-parts", "agpl-parts", "dev-only"] as const;
export type Area = (typeof AREAS)[number];

export const CONDITIONS = [
  "attribution",
  "license-text",
  "notice-file",
  "source-offer",
  "unmodified-only",
  "not-redistributed",
] as const;

export interface LicenseRule {
  readonly areas: readonly Area[];
  readonly conditions: readonly string[];
}

export interface PackageException {
  readonly ecosystem: "npm" | "nuget";
  readonly package: string;
  readonly license: string;
  readonly justification: string;
}

export interface LicenseMatrix {
  readonly licenses: ReadonlyMap<string, LicenseRule>;
  readonly exceptions: readonly PackageException[];
}

/** A third-party package and the repository areas that use it. */
export interface Dependency {
  readonly ecosystem: "npm" | "nuget";
  readonly name: string;
  readonly version: string;
  /** Declared license expression; `undefined` when the package declares none. */
  readonly license: string | undefined;
  readonly areas: ReadonlySet<Area>;
}

export const MATRIX_FILE = "license-matrix.yml";

function asRecord(value: unknown, what: string): Record<string, unknown> {
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    throw new Error(`${MATRIX_FILE}: ${what} must be a mapping`);
  }
  return value as Record<string, unknown>;
}

function asStrings(value: unknown, what: string): string[] {
  if (!Array.isArray(value) || value.some((item) => typeof item !== "string")) {
    throw new Error(`${MATRIX_FILE}: ${what} must be a list of strings`);
  }
  return value as string[];
}

function parseRule(id: string, raw: unknown): LicenseRule {
  const rule = asRecord(raw, `license ${id}`);
  const areas = asStrings(rule["areas"], `${id}.areas`);
  const conditions = asStrings(rule["conditions"], `${id}.conditions`);
  for (const area of areas) {
    if (!(AREAS as readonly string[]).includes(area)) {
      throw new Error(`${MATRIX_FILE}: ${id} has unknown area "${area}"`);
    }
  }
  for (const condition of conditions) {
    if (!(CONDITIONS as readonly string[]).includes(condition)) {
      throw new Error(`${MATRIX_FILE}: ${id} has unknown condition "${condition}"`);
    }
  }
  return { areas: areas as Area[], conditions };
}

function parseException(raw: unknown): PackageException {
  const { ecosystem, package: name, license, justification } = asRecord(raw, "exception");
  const isText = (value: unknown): value is string => typeof value === "string" && value !== "";
  if (
    (ecosystem !== "npm" && ecosystem !== "nuget") ||
    !isText(name) ||
    !isText(license) ||
    !isText(justification)
  ) {
    throw new Error(
      `${MATRIX_FILE}: every exception needs ecosystem (npm|nuget), package, license and justification`,
    );
  }
  return { ecosystem, package: name, license, justification };
}

export function parseMatrix(text: string): LicenseMatrix {
  const root = asRecord(parse(text), "document");
  const licenses = new Map<string, LicenseRule>();
  for (const [id, raw] of Object.entries(asRecord(root["licenses"], "licenses"))) {
    licenses.set(id, parseRule(id, raw));
  }
  const raw = root["exceptions"] ?? [];
  if (!Array.isArray(raw)) {
    throw new Error(`${MATRIX_FILE}: exceptions must be a list`);
  }
  const exceptions = (raw as unknown[]).map(parseException);
  for (const exception of exceptions) {
    if (!licenses.has(exception.license)) {
      throw new Error(
        `${MATRIX_FILE}: exception for ${exception.package} uses unlisted license ${exception.license}`,
      );
    }
  }
  return { licenses, exceptions };
}

export async function loadMatrix(repoRoot: string): Promise<LicenseMatrix> {
  return parseMatrix(await readFile(join(repoRoot, MATRIX_FILE), "utf8"));
}

export function findException(
  matrix: LicenseMatrix,
  ecosystem: "npm" | "nuget",
  name: string,
): PackageException | undefined {
  const wanted = name.toLowerCase();
  return matrix.exceptions.find(
    (e) => e.ecosystem === ecosystem && e.package.toLowerCase() === wanted,
  );
}

/** Splits an SPDX expression on a top-level keyword (`OR` / `AND`); parenthesized groups stay intact. */
function splitTopLevel(expression: string, keyword: "OR" | "AND"): string[] {
  const parts: string[] = [];
  let depth = 0;
  let current: string[] = [];
  for (const token of expression
    .replace(/([()])/g, " $1 ")
    .split(/\s+/)
    .filter(Boolean)) {
    if (depth === 0 && token === keyword) {
      parts.push(current.join(" "));
      current = [];
      continue;
    }
    current.push(token);
    depth += token === "(" ? 1 : token === ")" ? -1 : 0;
  }
  parts.push(current.join(" "));
  return parts;
}

/** Removes parentheses that enclose the whole expression. */
function unwrap(expression: string): string {
  const text = expression
    .trim()
    .replace(/([()])/g, " $1 ")
    .replace(/\s+/g, " ")
    .trim();
  if (!text.startsWith("( ") || !text.endsWith(" )")) {
    return text;
  }
  let depth = 0;
  const tokens = text.split(" ");
  for (const [index, token] of tokens.entries()) {
    depth += token === "(" ? 1 : token === ")" ? -1 : 0;
    if (depth === 0 && index < tokens.length - 1) {
      return text;
    }
  }
  return unwrap(tokens.slice(1, -1).join(" "));
}

/** Why an expression is not allowed in an area; `undefined` means allowed. */
export function explainExpression(
  matrix: LicenseMatrix,
  expression: string,
  area: Area,
): string | undefined {
  const text = unwrap(expression);
  const alternatives = splitTopLevel(text, "OR");
  if (alternatives.length > 1) {
    const reasons = alternatives.map((alt) => explainExpression(matrix, alt, area));
    return reasons.includes(undefined) ? undefined : reasons.join("; ");
  }
  const required = splitTopLevel(text, "AND");
  if (required.length > 1) {
    return required
      .map((part) => explainExpression(matrix, part, area))
      .find((reason) => reason !== undefined);
  }
  const id = text.replace(/\s+WITH\s+.*$/, "").replace(/\+$/, "");
  const rule = matrix.licenses.get(id);
  if (rule === undefined) {
    return `license "${id}" is not listed in ${MATRIX_FILE}`;
  }
  return rule.areas.includes(area) ? undefined : `license "${id}" is not allowed in ${area}`;
}

/** Violations for one dependency: every area that uses it must allow its license. */
export function checkDependency(matrix: LicenseMatrix, dependency: Dependency): string[] {
  const label = `${dependency.ecosystem} ${dependency.name}@${dependency.version}`;
  const license =
    findException(matrix, dependency.ecosystem, dependency.name)?.license ?? dependency.license;
  if (license === undefined || license.trim() === "") {
    return [`${label}: no license declared; add an exception with justification to ${MATRIX_FILE}`];
  }
  const problems: string[] = [];
  for (const area of dependency.areas) {
    const reason = explainExpression(matrix, license, area);
    if (reason !== undefined) {
      problems.push(`${label} (${license}) used in ${area}: ${reason}`);
    }
  }
  return problems;
}

export function checkDependencies(
  matrix: LicenseMatrix,
  dependencies: readonly Dependency[],
): string[] {
  return dependencies.flatMap((dependency) => checkDependency(matrix, dependency));
}

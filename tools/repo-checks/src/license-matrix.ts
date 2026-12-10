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
  /**
   * npm workspaces that are build tooling: their production dependencies run only at build time and
   * never ship, so they count as dev-only instead of the area of the workspace folder.
   */
  readonly buildTooling: readonly string[];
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
  const buildTooling = asStrings(root["buildTooling"] ?? [], "buildTooling");
  return { licenses, exceptions, buildTooling };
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

interface Cursor {
  readonly tokens: readonly string[];
  position: number;
}

type IdCheck = (id: string) => string | undefined;

function next(cursor: Cursor): string {
  const token = cursor.tokens[cursor.position] ?? "";
  cursor.position += 1;
  return token;
}

/** `atom := "(" or ")" | id ["WITH" exception]`; yields the reason it is not allowed, if any. */
function evaluateAtom(cursor: Cursor, check: IdCheck): string | undefined {
  const token = next(cursor);
  if (token === "(") {
    const reason = evaluateOr(cursor, check);
    next(cursor);
    return reason;
  }
  if (cursor.tokens[cursor.position] === "WITH") {
    cursor.position += 2;
  }
  return check(token.replace(/\+$/, ""));
}

/** `and := atom ("AND" atom)*`: every part must be allowed, the first reason is reported. */
function evaluateAnd(cursor: Cursor, check: IdCheck): string | undefined {
  let reason = evaluateAtom(cursor, check);
  while (cursor.tokens[cursor.position] === "AND") {
    cursor.position += 1;
    reason ??= evaluateAtom(cursor, check);
  }
  return reason;
}

/** `or := and ("OR" and)*`: one allowed alternative is enough, otherwise all reasons are reported. */
function evaluateOr(cursor: Cursor, check: IdCheck): string | undefined {
  const reasons = [evaluateAnd(cursor, check)];
  while (cursor.tokens[cursor.position] === "OR") {
    cursor.position += 1;
    reasons.push(evaluateAnd(cursor, check));
  }
  return reasons.includes(undefined) ? undefined : reasons.join("; ");
}

/** Why an expression is not allowed in an area; `undefined` means allowed. */
export function explainExpression(
  matrix: LicenseMatrix,
  expression: string,
  area: Area,
): string | undefined {
  const check: IdCheck = (id) => {
    const rule = matrix.licenses.get(id);
    if (rule === undefined) {
      return `license "${id}" is not listed in ${MATRIX_FILE}`;
    }
    return rule.areas.includes(area) ? undefined : `license "${id}" is not allowed in ${area}`;
  };
  const tokens = expression.match(/[()]|[^\s()]+/g) ?? [];
  return evaluateOr({ tokens, position: 0 }, check);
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

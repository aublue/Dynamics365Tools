// SPDX-License-Identifier: AGPL-3.0-only
import { parse } from "yaml";

type Json = Record<string, unknown>;

const PINNED_USES = /^[A-Za-z0-9_.-]+\/[A-Za-z0-9_./-]+@[0-9a-f]{40}$/;
const SENSITIVE_WORD = /secret|token|password|credential/i;
const DEPLOY_COMMAND = /\bsolution\s+deploy\b/;

const isRecord = (value: unknown): value is Json =>
  typeof value === "object" && value !== null && !Array.isArray(value);

const text = (value: unknown): string => (typeof value === "string" ? value : "");

const asRecord = (value: unknown): Json => (isRecord(value) ? value : {});

function triggers(workflow: Json): string[] {
  const on = workflow["on"];
  if (typeof on === "string") {
    return [on];
  }
  return Array.isArray(on) ? on.map(String) : Object.keys(asRecord(on));
}

function steps(job: Json): Json[] {
  // Stryker disable next-line ArrayDeclaration: equivalent, a non-object entry has no keys.
  return Array.isArray(job["steps"]) ? job["steps"].map(asRecord) : [];
}

function deploys(job: Json): boolean {
  return steps(job).some((step) => DEPLOY_COMMAND.test(text(step["run"])));
}

function usesProblems(where: string, step: Json): string[] {
  const uses = step["uses"];
  if (typeof uses !== "string" || uses.startsWith("./")) {
    return [];
  }
  const problems = PINNED_USES.test(uses)
    ? []
    : [`${where}: "${uses}" is not pinned by a 40-hex SHA`];
  if (
    uses.startsWith("actions/checkout@") &&
    asRecord(step["with"])["persist-credentials"] !== false
  ) {
    problems.push(`${where}: checkout must set persist-credentials: false`);
  }
  return problems;
}

function runProblems(where: string, step: Json): string[] {
  const run = step["run"];
  if (typeof run !== "string") {
    return [];
  }
  const problems: string[] = [];
  if (run.includes("${{")) {
    problems.push(`${where}: expressions in run scripts allow injection; pass them through env`);
  }
  for (const line of run.split("\n")) {
    const prints = /\b(echo|printf)\b/.test(line) || line.includes("set -x");
    if (prints && SENSITIVE_WORD.test(line) && !/GITHUB_(OUTPUT|PATH)/.test(line)) {
      problems.push(`${where}: a script line may print a secret: ${line.trim()}`);
    }
  }
  return problems;
}

function permissionProblems(where: string, permissions: unknown, allowIdToken: boolean): string[] {
  if (typeof permissions === "string") {
    return [`${where}: permissions must be an explicit map, not "${permissions}"`];
  }
  const problems: string[] = [];
  for (const [scope, level] of Object.entries(asRecord(permissions))) {
    const allowed = level === "read" || level === "none" || (scope === "id-token" && allowIdToken);
    if (!allowed) {
      problems.push(`${where}: permission ${scope}: ${String(level)} is not allowed here`);
    }
  }
  return problems;
}

function jobProblems(file: string, name: string, job: Json): string[] {
  const where = `${file}: job ${name}`;
  const hasEnvironment = job["environment"] !== undefined;
  const problems: string[] = [];
  if (job["permissions"] === undefined) {
    problems.push(`${where}: permissions must be set on the job`);
  }
  problems.push(...permissionProblems(where, job["permissions"], hasEnvironment));
  if (deploys(job) && !hasEnvironment) {
    problems.push(`${where}: a deploy job needs a GitHub Environment (required reviewers)`);
  }
  if (deploys(job) && job["needs"] === undefined) {
    problems.push(`${where}: a deploy job must depend on the build job`);
  }
  for (const [index, step] of steps(job).entries()) {
    problems.push(...usesProblems(`${where} step ${String(index + 1)}`, step));
    problems.push(...runProblems(`${where} step ${String(index + 1)}`, step));
  }
  return problems;
}

/** Lints one GitHub Actions workflow of the project template; returns the problems found. */
export function lintWorkflow(file: string, content: string): string[] {
  const workflow = asRecord(parse(content));
  const problems: string[] = [];
  if (triggers(workflow).includes("pull_request_target")) {
    problems.push(`${file}: pull_request_target is not allowed`);
  }
  if (/\bsecrets\./.test(content)) {
    problems.push(`${file}: secrets are not used; authenticate with federated credentials`);
  }
  if (workflow["permissions"] === undefined) {
    problems.push(`${file}: top-level permissions must be set`);
  }
  problems.push(...permissionProblems(file, workflow["permissions"], false));
  for (const [name, job] of Object.entries(asRecord(workflow["jobs"]))) {
    problems.push(...jobProblems(file, name, asRecord(job)));
  }
  return problems;
}

/** Lints a composite action: every external `uses:` must be pinned. */
export function lintCompositeAction(file: string, content: string): string[] {
  const list = asRecord(asRecord(parse(content))["runs"])["steps"];
  // Stryker disable next-line ArrayDeclaration: equivalent, a non-object entry has no keys.
  const items = Array.isArray(list) ? list.map(asRecord) : [];
  return items.flatMap((step, index) => [
    ...usesProblems(`${file} step ${String(index + 1)}`, step),
    ...runProblems(`${file} step ${String(index + 1)}`, step),
  ]);
}

/** The environments of the jobs that run a deployment, in file order. */
export function deployEnvironments(content: string): string[] {
  const jobs = asRecord(asRecord(parse(content))["jobs"]);
  return Object.values(jobs)
    .map(asRecord)
    .filter(deploys)
    .map((job) => text(job["environment"]));
}

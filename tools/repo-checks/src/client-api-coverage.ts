// SPDX-License-Identifier: AGPL-3.0-only
import { readFile, writeFile } from "node:fs/promises";
import { join } from "node:path";
import type { Step } from "./runner.ts";

/** Source data of the client API coverage inventory, repo-relative. */
export const COVERAGE_JSON = "docs/client-api-coverage.json";
/** Markdown generated from {@link COVERAGE_JSON}. */
export const COVERAGE_MARKDOWN = "docs/client-api-coverage.md";

const DOCS_BASE = "https://learn.microsoft.com/power-apps/developer/model-driven-apps/";
const LEVELS = ["yes", "partial", "no"] as const;
const ON_PREM = ["yes", "no", "unknown"] as const;

export type Level = (typeof LEVELS)[number];

/** One member of the client API and what the toolkit offers for it. */
export interface CoverageMember {
  readonly name: string;
  readonly kind: string;
  /** Documented for Dynamics 365 Customer Engagement (on-premises) 9.1. */
  readonly onPrem91: (typeof ON_PREM)[number];
  readonly runtime: Level;
  readonly fake: Level;
  /** Identifier that tests and `runtimeRef` contain; defaults to `name`. */
  readonly symbol?: string;
  /** Key of the fake object that must offer the member; defaults to the namespace probe. */
  readonly probe?: string;
  /** Property the probe must have; defaults to `symbol`. */
  readonly fakeMember?: string;
  /** Runtime source file that uses the member. */
  readonly runtimeRef?: string;
  readonly deprecated?: boolean;
  readonly tests: readonly string[];
  readonly notes?: string;
}

export interface CoverageNamespace {
  readonly id: string;
  readonly title: string;
  /** Page below the model-driven apps developer guide, or an absolute URL. */
  readonly docs: string;
  readonly probe?: string;
  readonly members: readonly CoverageMember[];
}

export interface CoverageGap {
  readonly title: string;
  /** `<namespace id>/<member name>`. */
  readonly member: string;
  readonly why: string;
}

export interface CoverageDocument {
  readonly source: string;
  readonly onPremSource: string;
  readonly reviewed: string;
  readonly liveVerified: string;
  readonly namespaces: readonly CoverageNamespace[];
  readonly gaps: readonly CoverageGap[];
}

/** Identifier of a member in tests and source files. */
export const symbolOf = (member: CoverageMember): string => member.symbol ?? member.name;

/** Property a fake probe must offer for the member. */
export const fakeMemberOf = (member: CoverageMember): string =>
  member.fakeMember ?? symbolOf(member);

/** Probe key of a member: its own or that of its namespace. */
export const probeOf = (namespace: CoverageNamespace, member: CoverageMember): string | undefined =>
  member.probe ?? namespace.probe;

function isOneOf(values: readonly string[], value: unknown): boolean {
  return values.includes(value as string);
}

function memberFindings(namespace: CoverageNamespace, member: CoverageMember): string[] {
  const rules: [boolean, string][] = [
    [!isOneOf(ON_PREM, member.onPrem91), "onPrem91 must be yes, no or unknown"],
    [
      !isOneOf(LEVELS, member.runtime) || !isOneOf(LEVELS, member.fake),
      "runtime and fake must be yes, partial or no",
    ],
    [
      member.fake !== "no" && probeOf(namespace, member) === undefined,
      "implemented by the fake but has no probe",
    ],
    [member.runtime === "yes" && member.runtimeRef === undefined, "runtime yes needs a runtimeRef"],
  ];
  return rules
    .filter(([violated]) => violated)
    .map(([, message]) => `${namespace.id}/${member.name}: ${message}`);
}

/** Structural findings: unknown levels, duplicate members, implemented members without probe, dangling gaps. */
export function validateCoverage(doc: CoverageDocument): string[] {
  const keys = doc.namespaces.flatMap((namespace) =>
    namespace.members.map((member) => `${namespace.id}/${member.name}`),
  );
  const known = new Set(keys);
  return [
    ...keys
      .filter((key, index) => keys.indexOf(key) !== index)
      .map((key) => `${key}: duplicate member`),
    ...doc.namespaces.flatMap((namespace) =>
      namespace.members.flatMap((member) => memberFindings(namespace, member)),
    ),
    ...doc.gaps
      .filter((gap) => !known.has(gap.member))
      .map((gap) => `gap "${gap.title}": unknown member ${gap.member}`),
  ];
}

/** Findings for referenced files that are missing or do not mention the member. */
export async function checkReferences(repoRoot: string, doc: CoverageDocument): Promise<string[]> {
  const findings: string[] = [];
  for (const namespace of doc.namespaces) {
    for (const member of namespace.members) {
      const key = `${namespace.id}/${member.name}`;
      for (const file of [...member.tests, ...[member.runtimeRef ?? []].flat()]) {
        findings.push(...(await fileFindings(repoRoot, key, file, symbolOf(member))));
      }
    }
  }
  return findings;
}

async function fileFindings(
  repoRoot: string,
  key: string,
  file: string,
  symbol: string,
): Promise<string[]> {
  const content = await readFile(join(repoRoot, file)).catch(() => undefined);
  if (content === undefined) {
    return [`${key}: ${file} does not exist`];
  }
  return content.includes(symbol) ? [] : [`${key}: ${file} does not mention ${symbol}`];
}

const escapeCell = (text: string): string => text.replaceAll("|", "\\|");

/** Short label of a test file: package folder and file name, e.g. `xrm-fake/control`. */
export function testLabel(path: string): string {
  const parts = path.split("/");
  const at = parts.lastIndexOf("test");
  return `${parts[at - 1] ?? ""}/${parts
    .slice(at + 1)
    .join("/")
    .replace(/\.test\.ts$/, "")}`;
}

function docsUrl(docs: string): string {
  return docs.startsWith("https://") ? docs : DOCS_BASE + docs;
}

const count = (members: readonly CoverageMember[], test: (m: CoverageMember) => boolean): number =>
  members.filter(test).length;

const percent = (part: number, total: number): string =>
  `${String(part)} (${String(Math.round((100 * part) / total))}%)`;

function summaryRow(title: string, members: readonly CoverageMember[]): string {
  const total = members.length;
  const levels = (field: "runtime" | "fake"): string =>
    `${String(count(members, (m) => m[field] === "yes"))} / ${percent(
      count(members, (m) => m[field] !== "no"),
      total,
    )}`;
  return `| ${title} | ${String(total)} | ${percent(
    count(members, (m) => m.onPrem91 === "yes"),
    total,
  )} | ${levels("runtime")} | ${levels("fake")} | ${percent(
    count(members, (m) => m.tests.length > 0),
    total,
  )} |`;
}

function memberRow(member: CoverageMember): string {
  const name = `\`${member.name}\`${member.deprecated === true ? " (deprecated)" : ""}`;
  const tests = member.tests.map(testLabel).join(", ");
  return `| ${escapeCell(name)} | ${member.kind} | ${member.onPrem91} | ${member.runtime} | ${member.fake} | ${tests} | ${escapeCell(member.notes ?? "")} |`;
}

const LEGEND = `- **9.1 on-prem**: documented for Dynamics 365 Customer Engagement (on-premises) 9.1, the lab version (\`unknown\`: not verifiable from the on-premises reference).
- **Typed runtime**: \`yes\` = the form runtime or a \`@d365tools\` package calls or wraps the member (handler lists, \`IFieldWriter\`, save cancellation, notifications, Web API client); \`partial\` = reachable with checked names and \`@types/xrm\` types through the generated form context, without a wrapper; \`no\` = only through the raw platform object.
- **xrm-fake**: \`yes\` = implemented with platform behaviour; \`partial\` = present but simplified (fixed values, recorded only); \`no\` = missing or throws \`XrmFakeError\`.
- **Tests**: test files (package/file) that use the member; for members the fake does not support, tests that assert the clear error.
- **Live**: no client-side member has been verified against a real Dataverse or CRM environment yet.`;

/** Renders the markdown page from the inventory. */
export function renderCoverage(doc: CoverageDocument): string {
  const all = doc.namespaces.flatMap((namespace) => namespace.members);
  const lines = [
    "# Client API coverage",
    "",
    `<!-- Generated from ${COVERAGE_JSON} by \`npm run docs:client-api\`. Do not edit. -->`,
    "",
    `Inventory of the [model-driven apps Client API](${doc.source}) (reviewed ${doc.reviewed}; on-premises: [9.1 reference](${doc.onPremSource})) and what the toolkit implements and tests for each member. Live-verified members: ${doc.liveVerified}.`,
    "",
    "## Legend",
    "",
    LEGEND,
    "",
    "## Summary",
    "",
    "Counts per namespace. `a / b (p%)`: `a` members at `yes`, `b` at `yes` or `partial`, `p` = `b` in percent of all members.",
    "",
    "| Namespace | Members | 9.1 on-prem | Typed runtime | xrm-fake | Tested |",
    "| --- | --: | --: | --: | --: | --: |",
    ...doc.namespaces.map((namespace) => summaryRow(namespace.title, namespace.members)),
    summaryRow("**Total**", all),
    "",
    `## Top ${String(doc.gaps.length)} gaps`,
    "",
    ...doc.gaps.map(
      (gap, index) => `${String(index + 1)}. **${gap.title}** (\`${gap.member}\`): ${gap.why}`,
    ),
    "",
    "## Members",
    ...doc.namespaces.flatMap((namespace) => [
      "",
      `### ${namespace.title}`,
      "",
      `Reference: <${docsUrl(namespace.docs)}>`,
      "",
      "| Member | Kind | 9.1 on-prem | Typed runtime | xrm-fake | Tests | Notes |",
      "| --- | --- | --- | --- | --- | --- | --- |",
      ...namespace.members.map(memberRow),
    ]),
  ];
  return `${lines.join("\n")}\n`;
}

export async function loadCoverage(repoRoot: string): Promise<CoverageDocument> {
  return JSON.parse(await readFile(join(repoRoot, COVERAGE_JSON), "utf8")) as CoverageDocument;
}

/** All findings: structure, references and drift of the generated markdown. */
export async function checkClientApiCoverage(repoRoot: string): Promise<string[]> {
  const doc = await loadCoverage(repoRoot);
  const current = await readFile(join(repoRoot, COVERAGE_MARKDOWN), "utf8").catch(() => undefined);
  const drift =
    current === renderCoverage(doc)
      ? []
      : [`${COVERAGE_MARKDOWN} is out of date; run npm run docs:client-api`];
  return [...validateCoverage(doc), ...(await checkReferences(repoRoot, doc)), ...drift];
}

/** Regenerates the markdown from the inventory. */
export async function writeClientApiCoverage(repoRoot: string): Promise<void> {
  await writeFile(join(repoRoot, COVERAGE_MARKDOWN), renderCoverage(await loadCoverage(repoRoot)));
}

/** Pipeline step of `check:fast` and `check:full`. */
export function clientApiCoverageStep(repoRoot: string): Step {
  return {
    name: "client api coverage",
    run: async () => {
      const findings = await checkClientApiCoverage(repoRoot);
      if (findings.length > 0) {
        throw new Error(
          `client api coverage: ${String(findings.length)} finding(s)\n${findings.join("\n")}`,
        );
      }
      return "";
    },
  };
}

// SPDX-License-Identifier: AGPL-3.0-only
import { posix } from "node:path";

/**
 * Drift check of the agent instructions that ship with the project template (docs/adr/0058): every `dvt` command and
 * option, npm script, MCP server option and tool, analyzer id, package and path that the docs name in code spans must
 * exist, and the tool adapters may only point to AGENTS.md.
 */

/** Help of one `dvt` command: its subcommands and its options (aliases included). */
export interface CommandHelp {
  readonly commands: ReadonlySet<string>;
  readonly options: ReadonlySet<string>;
}

/** What exists, as seen from a project made from the template. */
export interface AgentDocsContext {
  /** Template-relative files of the packed template (template files, overlay and copied root files). */
  readonly files: ReadonlySet<string>;
  /** npm scripts per workspace; `""` is the project root. */
  readonly scripts: ReadonlyMap<string, ReadonlySet<string>>;
  /** `dvt` help per command path (`""` is the root, `solution export` a subcommand). */
  readonly dvt: ReadonlyMap<string, CommandHelp>;
  readonly analyzers: ReadonlySet<string>;
  readonly mcpTools: ReadonlySet<string>;
  readonly mcpOptions: ReadonlySet<string>;
  readonly mcpToolsets: ReadonlySet<string>;
  /** Commands of the local .NET tools of the template (`dvt`, `pac`, `d365tools-mcp`). */
  readonly toolCommands: ReadonlySet<string>;
  /** Published npm package names (`@d365tools/...`). */
  readonly packages: ReadonlySet<string>;
  /** Texts of the template files outside the agent docs; snake_case names that are no MCP tools occur in them. */
  readonly corpus: readonly string[];
}

/** Instruction files that are pure pointers to AGENTS.md. */
export const ADAPTERS = [
  "CLAUDE.md",
  ".github/copilot-instructions.md",
  ".cursor/rules/agents.mdc",
];
/** MCP client configurations of the template. */
export const MCP_CONFIGS = [".mcp.json", ".cursor/mcp.json", ".vscode/mcp.json"];
export const AGENT_DOC_FOLDERS = ["backend", "frontend", "pcf", "solutions", "configdata", "infra"];
export const ROOT_DOC_MAX_LINES = 400;
export const AREA_DOC_MAX_LINES = 150;
export const ADAPTER_MAX_LINES = 12;
export const SKILL_MAX_LINES = 25;

const BUILD_OUTPUT = new Set([
  "bin",
  "obj",
  "dist",
  "out",
  "node_modules",
  "coverage",
  "TestResults",
]);
const NOT_A_PATH = /[<>*{}$=:"'`()[\]\\]/;
const SOURCE_FILE = /^[\w.-]+\.(?:cs|ts|yml|mdc)$/;
const SNAKE_CASE = /^[a-z]+(?:_[a-z]+)+$/;
const NPM_BUILTINS = new Set(["ci", "install", "audit"]);
const WRITE_OPTIONS = ["--allow-write", "--allow-production-write"];

/** Code spans of a Markdown text: inline spans and the lines of fenced blocks without shell comments. */
export function codeSpans(text: string): string[] {
  const spans: string[] = [];
  let fenced = false;
  for (const line of text.split("\n")) {
    if (line.trimStart().startsWith("```")) {
      fenced = !fenced;
    } else if (fenced) {
      spans.push(line.replace(/\s#\s.*/, ""));
    } else {
      spans.push(...(line.match(/`[^`]+`/g) ?? []).map((span) => span.slice(1, -1)));
    }
  }
  return spans.map((span) => span.trim()).filter((span) => span !== "");
}

const words = (span: string): string[] => span.split(/\s+/);

function folderExists(files: ReadonlySet<string>, folder: string): boolean {
  return [...files].some((file) => file.startsWith(`${folder}/`));
}

function pathExists(context: AgentDocsContext, docDir: string, path: string): boolean {
  const bare = path.replace(/\/$/, "");
  return [bare, posix.join(docDir, bare)].some(
    (candidate) => context.files.has(candidate) || folderExists(context.files, candidate),
  );
}

/** Whether a path lies in build output, which the template does not hold and the docs may name. */
export function isBuildOutput(path: string): boolean {
  return path.split("/").some((segment) => BUILD_OUTPUT.has(segment));
}

function isCheckedPath(word: string): boolean {
  return (
    word.includes("/") &&
    !word.startsWith("/") &&
    !word.startsWith("@") &&
    !NOT_A_PATH.test(word) &&
    !isBuildOutput(word)
  );
}

function pathFindings(context: AgentDocsContext, docDir: string, span: string): string[] {
  const findings: string[] = [];
  for (const word of words(span).map((w) => w.replace(/[,;.]$/, ""))) {
    if (isCheckedPath(word) && !pathExists(context, docDir, word)) {
      findings.push(`path ${word} does not exist`);
    } else if (
      SOURCE_FILE.test(word) &&
      ![...context.files].some((f) => posix.basename(f) === word)
    ) {
      findings.push(`file ${word} does not exist`);
    }
  }
  return findings;
}

function optionFindings(help: CommandHelp, what: string, rest: readonly string[]): string[] {
  return rest
    .filter((word) => word.startsWith("-"))
    .map((word) => word.replace(/=.*/, ""))
    .filter((option) => !help.options.has(option))
    .map((option) => `${what} has no option ${option}`);
}

function commandPath(
  context: AgentDocsContext,
  tokens: readonly string[],
): { path: string[]; help: CommandHelp | undefined } {
  const path: string[] = [];
  let help = context.dvt.get("");
  for (const token of tokens) {
    if (help?.commands.has(token) !== true) {
      break;
    }
    path.push(token);
    help = context.dvt.get(path.join(" "));
  }
  return { path, help };
}

/** Checks a `dvt ...` command line against the help of the CLI. */
export function dvtFindings(context: AgentDocsContext, span: string): string[] {
  const all = words(span);
  const tokens = all.slice(all.indexOf("dvt") + 1).filter((word) => word !== "--");
  const { path, help } = commandPath(context, tokens);
  const what = ["dvt", ...path].join(" ");
  const next = tokens[path.length] ?? "-";
  if (help === undefined) {
    return [`${what} has no help snapshot`];
  }
  // A placeholder such as `<command>` stands for any subcommand of a group.
  if (help.commands.size > 0 && next.startsWith("<")) {
    return [];
  }
  return help.commands.size > 0 && !next.startsWith("-")
    ? [`${what} has no command ${next}`]
    : optionFindings(help, what, tokens);
}

function workspaceOf(tokens: readonly string[]): string {
  return tokens.includes("--workspace") ? (tokens[tokens.indexOf("--workspace") + 1] ?? "") : "";
}

function scriptFindings(context: AgentDocsContext, script: string, workspace: string): string[] {
  const where = workspace === "" ? "the project root" : workspace;
  return context.scripts.get(workspace)?.has(script) === true
    ? []
    : [`npm script ${script} does not exist in ${where}`];
}

/** Checks an `npm ...` command line against the scripts of the project and its workspaces. */
export function npmFindings(context: AgentDocsContext, span: string): string[] {
  const all = words(span);
  const tokens = all.slice(all.indexOf("npm") + 1);
  const verb = tokens[0] ?? "";
  if (NPM_BUILTINS.has(verb) || tokens.includes("--if-present")) {
    return [];
  }
  if (verb !== "test" && verb !== "run") {
    return [`npm ${verb} is not an npm command the project uses`];
  }
  const script = verb === "test" ? "test" : (tokens[1] ?? "");
  return scriptFindings(context, script, workspaceOf(tokens));
}

function mcpOptionFindings(context: AgentDocsContext, span: string): string[] {
  return words(span)
    .filter((word) => /^--\w/.test(word) && !context.mcpOptions.has(word))
    .map((option) => `d365tools-mcp has no option ${option}`);
}

function nameFindings(context: AgentDocsContext, span: string): string[] {
  const findings: string[] = [];
  const pkg = /^(@d365tools\/[\w-]+)/.exec(span)?.[1];
  if (pkg !== undefined && !context.packages.has(pkg)) {
    findings.push(`package ${pkg} does not exist`);
  }
  if (
    SNAKE_CASE.test(span) &&
    !context.mcpTools.has(span) &&
    !context.corpus.some((text) => text.includes(span))
  ) {
    findings.push(`${span} is neither an MCP tool nor a name of the template`);
  }
  return findings;
}

function spanFindings(context: AgentDocsContext, docDir: string, span: string): string[] {
  const tokens = words(span);
  return [
    ...(tokens.includes("dvt") ? dvtFindings(context, span) : []),
    ...(tokens.includes("npm") ? npmFindings(context, span) : []),
    ...(tokens.includes("d365tools-mcp") ? mcpOptionFindings(context, span) : []),
    ...nameFindings(context, span),
    ...pathFindings(context, docDir, span),
  ];
}

function maxLines(file: string): number {
  if (file.endsWith("SKILL.md")) {
    return SKILL_MAX_LINES;
  }
  if (ADAPTERS.includes(file)) {
    return ADAPTER_MAX_LINES;
  }
  return file === "AGENTS.md" ? ROOT_DOC_MAX_LINES : AREA_DOC_MAX_LINES;
}

const contentLines = (text: string): number =>
  text.split("\n").filter((line) => line.trim() !== "").length;

function shapeFindings(file: string, text: string): string[] {
  const findings: string[] = [];
  if (contentLines(text) > maxLines(file)) {
    findings.push(`has more than ${String(maxLines(file))} lines; move details into area files`);
  }
  if (file !== "AGENTS.md" && !text.includes("AGENTS.md")) {
    findings.push("does not point to AGENTS.md");
  }
  return findings;
}

/** An adapter holds no rules of its own: no code blocks, and code spans only name AGENTS.md files or folders. */
export function adapterFindings(file: string, text: string): string[] {
  const findings: string[] = [];
  if (text.includes("```")) {
    findings.push("must not contain code blocks");
  }
  for (const span of codeSpans(text).filter((s) => !s.endsWith("AGENTS.md") && !s.endsWith("/"))) {
    findings.push(`may only reference AGENTS.md, not ${span}`);
  }
  if (file === "CLAUDE.md" && !text.split("\n").includes("@AGENTS.md")) {
    findings.push("must import AGENTS.md with a line @AGENTS.md");
  }
  return findings;
}

function skillFindings(file: string, text: string): string[] {
  const name = /^name: (\S+)/m.exec(text)?.[1];
  const folder = posix.basename(posix.dirname(file));
  return name === folder ? [] : [`skill name ${String(name)} must equal its folder ${folder}`];
}

/** All findings of one agent doc (`AGENTS.md`, an adapter or a skill), as `<file>: <finding>`. */
export function checkAgentDoc(context: AgentDocsContext, file: string, text: string): string[] {
  const docDir = posix.dirname(file);
  const unknownIds = [...new Set(text.match(/D365T\d{3}/g) ?? [])].filter(
    (id) => !context.analyzers.has(id),
  );
  const findings = [
    ...shapeFindings(file, text),
    ...(ADAPTERS.includes(file) ? adapterFindings(file, text) : []),
    ...(file.endsWith("SKILL.md") ? skillFindings(file, text) : []),
    ...unknownIds.map((id) => `analyzer ${id} does not exist`),
    ...codeSpans(text).flatMap((span) => spanFindings(context, docDir, span)),
  ];
  return findings.map((finding) => `${file}: ${finding}`);
}

type Json = Record<string, unknown>;

function serverFindings(context: AgentDocsContext, name: string, server: Json): string[] {
  const args = Array.isArray(server["args"]) ? server["args"].map(String) : [];
  const tool = args[args.indexOf("run") + 1] ?? "";
  const toolsets = (args[args.indexOf("--toolsets") + 1] ?? "").split(",");
  const findings = [
    ...mcpOptionFindings(context, args.join(" ")),
    ...WRITE_OPTIONS.filter((option) => args.includes(option)).map(
      (option) => `${option} must not be a default`,
    ),
  ];
  if (server["command"] !== "dotnet" || !context.toolCommands.has(tool)) {
    findings.push(`must run a local tool with "dotnet tool run", not ${tool}`);
  }
  if (!args.includes("--profile") || !args.includes("--toolsets")) {
    findings.push("must name --profile and --toolsets");
  }
  findings.push(
    ...toolsets
      .filter((toolset) => !context.mcpToolsets.has(toolset))
      .map((toolset) => `toolset ${toolset} does not exist`),
  );
  return findings.map((finding) => `server ${name}: ${finding}`);
}

/** Checks an MCP client configuration: read-only servers of the local `d365tools-mcp` tool, no secrets. */
export function checkMcpConfig(context: AgentDocsContext, file: string, text: string): string[] {
  const json = JSON.parse(text) as Json;
  const servers = (json["mcpServers"] ?? json["servers"] ?? {}) as Record<string, Json>;
  const findings = Object.entries(servers).flatMap(([name, server]) =>
    serverFindings(context, name, server),
  );
  if (Object.keys(servers).length === 0) {
    findings.push("defines no server");
  }
  if (/secret|password|token/i.test(text)) {
    findings.push("must not hold secrets");
  }
  return findings.map((finding) => `${file}: ${finding}`);
}

/** Whether a template file is an agent doc whose code spans are checked. */
export function isAgentDoc(file: string): boolean {
  return (
    posix.basename(file) === "AGENTS.md" ||
    ADAPTERS.includes(file) ||
    (file.startsWith(".claude/skills/") && file.endsWith("/SKILL.md"))
  );
}

/** The agent docs and MCP configurations that every project made from the template must have. */
export function requiredFiles(): string[] {
  return [
    "AGENTS.md",
    ...AGENT_DOC_FOLDERS.map((folder) => `${folder}/AGENTS.md`),
    ...ADAPTERS,
    ...MCP_CONFIGS,
  ];
}

/** Checks the agent docs and MCP configurations of the template; `read` returns a template file. */
export async function checkTemplateDocs(
  context: AgentDocsContext,
  read: (file: string) => Promise<string>,
): Promise<string[]> {
  const findings = requiredFiles()
    .filter((file) => !context.files.has(file))
    .map((file) => `${file}: missing`);
  for (const file of [...context.files].filter(isAgentDoc)) {
    findings.push(...checkAgentDoc(context, file, await read(file)));
  }
  for (const file of MCP_CONFIGS.filter((f) => context.files.has(f))) {
    findings.push(...checkMcpConfig(context, file, await read(file)));
  }
  return findings;
}

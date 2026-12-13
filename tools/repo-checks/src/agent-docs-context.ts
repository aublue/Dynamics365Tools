// SPDX-License-Identifier: AGPL-3.0-only
import { readdir, readFile } from "node:fs/promises";
import { join, posix } from "node:path";
import {
  checkTemplateDocs,
  isAgentDoc,
  isBuildOutput,
  MCP_CONFIGS,
  type AgentDocsContext,
  type CommandHelp,
} from "./agent-docs.ts";
import { findNpmPackages, listFiles, OVERLAY_DIR, ROOT_FILES, TEMPLATE_DIR } from "./pack.ts";

/** Help snapshots of every `dvt` command; the tests of the CLI keep them equal to the real help output. */
export const HELP_SNAPSHOTS = join("tests", "tools", "D365Tools.Cli.Tests", "Snapshots");
export const ANALYZER_RELEASES = join("src", "runtime", "dotnet", "D365Tools.Analyzers");
export const MCP_TOOL_DEFINITIONS = join("src", "tools", "D365Tools.Mcp", "Tools", "Definitions");
export const MCP_README = join("src", "tools", "D365Tools.Mcp", "README.md");

type Json = Record<string, unknown>;

/** The lines after a `<title>:` line up to the next blank line. */
export function section(text: string, title: string): string[] {
  const lines = text.split("\n");
  const start = lines.indexOf(`${title}:`);
  if (start < 0) {
    return [];
  }
  const rest = lines.slice(start + 1);
  const end = rest.findIndex((line) => line.trim() === "");
  return end < 0 ? rest : rest.slice(0, end);
}

function commandPathOf(usage: readonly string[]): string {
  const words = usage.flatMap((line) => line.trim().split(/\s+/));
  const path: string[] = [];
  for (const word of words.slice(1)) {
    if (!/^[a-z]/.test(word)) {
      break;
    }
    path.push(word);
  }
  return path.join(" ");
}

/** Parses one help text of `dvt`: the command path from its usage line, its subcommands and options. */
export function parseHelp(text: string): { path: string; help: CommandHelp } {
  const commands = section(text, "Commands").map((line) => line.trim().replace(/\s.*/, ""));
  const options = section(text, "Options").flatMap((line) =>
    [
      ...line
        .trim()
        .replace(/\s{2,}.*/, "")
        .matchAll(/(?:^|, )(--?[\w?-]+)/g),
    ].map((match) => String(match[1])),
  );
  return {
    path: commandPathOf(section(text, "Usage")),
    help: { commands: new Set(commands), options: new Set(options) },
  };
}

/** The options (`| \`--name ...\` |` rows) and toolsets (`Enabled toolsets: ...`) of the MCP server README. */
export function parseMcpReadme(text: string): { options: Set<string>; toolsets: Set<string> } {
  const options = [...text.matchAll(/^\| `(--[\w-]+)/gm)].map((match) => String(match[1]));
  const toolsets = [...text.matchAll(/Enabled toolsets: ([^|]*)/g)].flatMap((match) =>
    [...String(match[1]).matchAll(/`(\w+)`/g)].map((name) => String(name[1])),
  );
  return { options: new Set(options), toolsets: new Set(toolsets) };
}

/** Analyzer ids of the Roslyn release tracking files (`D365T001 | Dataverse | Error | ...`). */
export function parseAnalyzerIds(text: string): string[] {
  return [...text.matchAll(/^(D365T\d{3}) \|/gm)].map((match) => String(match[1]));
}

const readText = (path: string): Promise<string> => readFile(path, "utf8");
const readJson = async (path: string): Promise<Json> => JSON.parse(await readText(path)) as Json;
const scriptNames = (manifest: Json): Set<string> =>
  new Set(Object.keys(manifest["scripts"] ?? {}));

async function loadScripts(root: string): Promise<Map<string, Set<string>>> {
  const overlay = await readJson(join(root, OVERLAY_DIR, "package.json"));
  const scripts = new Map([["", scriptNames(overlay)]]);
  for (const workspace of overlay["workspaces"] as string[]) {
    const manifest = await readJson(join(root, TEMPLATE_DIR, workspace, "package.json"));
    scripts.set(workspace, scriptNames(manifest));
  }
  return scripts;
}

async function loadHelp(root: string): Promise<Map<string, CommandHelp>> {
  const dir = join(root, HELP_SNAPSHOTS);
  const help = new Map<string, CommandHelp>();
  for (const file of await readdir(dir)) {
    const parsed = parseHelp(await readText(join(dir, file)));
    help.set(parsed.path, parsed.help);
  }
  return help;
}

async function loadAnalyzers(root: string): Promise<Set<string>> {
  const files = ["AnalyzerReleases.Shipped.md", "AnalyzerReleases.Unshipped.md"];
  const texts = await Promise.all(
    files.map((file) => readText(join(root, ANALYZER_RELEASES, file))),
  );
  return new Set(texts.flatMap(parseAnalyzerIds));
}

async function loadToolCommands(root: string): Promise<Set<string>> {
  const manifest = await readJson(join(root, TEMPLATE_DIR, ".config", "dotnet-tools.json"));
  const tools = Object.values(manifest["tools"] as Record<string, { commands: string[] }>);
  return new Set(tools.flatMap((tool) => tool.commands));
}

function loadCorpus(root: string, files: readonly string[]): Promise<string[]> {
  const sources = files.filter((file) => !isAgentDoc(file) && !MCP_CONFIGS.includes(file));
  return Promise.all(sources.map((file) => readText(join(root, TEMPLATE_DIR, file))));
}

/** Loads what exists for a project made from the template, from the repository sources. */
export async function loadAgentDocsContext(root: string): Promise<AgentDocsContext> {
  // The file system, not git: mutation testing runs in a copy of the repository that git ignores.
  const template = (await listFiles(join(root, TEMPLATE_DIR))).filter(
    (file) => !isBuildOutput(file),
  );
  // The packed template also has the overlay and the root files it copies.
  const files = [...template, ...(await listFiles(join(root, OVERLAY_DIR))), ...ROOT_FILES];
  const mcp = parseMcpReadme(await readText(join(root, MCP_README)));
  const definitions = await readdir(join(root, MCP_TOOL_DEFINITIONS));
  return {
    files: new Set(files),
    scripts: await loadScripts(root),
    dvt: await loadHelp(root),
    analyzers: await loadAnalyzers(root),
    mcpTools: new Set(definitions.map((file) => posix.basename(file, ".json"))),
    mcpOptions: mcp.options,
    mcpToolsets: mcp.toolsets,
    toolCommands: await loadToolCommands(root),
    packages: new Set((await findNpmPackages(root)).map((pkg) => String(pkg.manifest["name"]))),
    corpus: await loadCorpus(root, template),
  };
}

/** The drift check of the template agent docs (step "agent docs check" of `check:fast` and `check:full`). */
export async function checkAgentDocs(root: string): Promise<string[]> {
  return checkTemplateDocs(await loadAgentDocsContext(root), (file) =>
    readText(join(root, TEMPLATE_DIR, file)),
  );
}

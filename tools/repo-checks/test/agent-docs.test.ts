// SPDX-License-Identifier: AGPL-3.0-only
import { describe, expect, it } from "vitest";
import {
  ADAPTERS,
  adapterFindings,
  checkAgentDoc,
  checkMcpConfig,
  checkTemplateDocs,
  codeSpans,
  dvtFindings,
  isAgentDoc,
  MCP_CONFIGS,
  npmFindings,
  requiredFiles,
  type AgentDocsContext,
  type CommandHelp,
} from "../src/agent-docs.ts";

const help = (commands: string[], options: string[]): CommandHelp => ({
  commands: new Set(commands),
  options: new Set(options),
});

const context: AgentDocsContext = {
  files: new Set([
    "AGENTS.md",
    "README.md",
    "backend/AGENTS.md",
    "backend/Plugins/Plugins.csproj",
    "backend/Plugins/ScoreRules.cs",
    "backend/Plugins.Tests/Tests.csproj",
    "frontend/test/form.test.ts",
    ".github/workflows/ci.yml",
    ".cursor/rules/agents.mdc",
  ]),
  scripts: new Map([
    ["", new Set(["test", "gen", "build"])],
    ["frontend", new Set(["test", "build:dev"])],
  ]),
  dvt: new Map([
    ["", help(["solution", "data"], ["--json"])],
    ["solution", help(["export"], ["--json"])],
    ["solution export", help([], ["--out", "--json", "-?"])],
  ]),
  analyzers: new Set(["D365T001", "D365T002"]),
  mcpTools: new Set(["retrieve_multiple"]),
  mcpOptions: new Set(["--profile", "--toolsets", "--allow-write", "--allow-production-write"]),
  mcpToolsets: new Set(["data", "metadata"]),
  toolCommands: new Set(["dvt", "d365tools-mcp"]),
  packages: new Set(["@d365tools/validation"]),
  corpus: ["other text", '{ "table": "acme_setting" }'],
};

const AREA = "backend/AGENTS.md";
const POINTER = "See ../AGENTS.md first.\n";
/** Findings of code spans in an area doc that otherwise has no findings. */
const check = (text: string, file = AREA): string[] =>
  checkAgentDoc(context, file, `${POINTER}${text}`).map((finding) =>
    finding.slice(file.length + 2),
  );
const lines = (count: number): string => "x\n".repeat(count);

describe("codeSpans", () => {
  it("reads inline spans and fenced lines without shell comments", () => {
    const text = [
      "Run `npm test` and `dvt solution  export`.",
      "  ```bash",
      "npm run gen   # regenerate # twice",
      "a#b",
      "",
      "  ```",
      "after `x`, not ``.",
    ].join("\n");

    expect(codeSpans(text)).toEqual([
      "npm test",
      "dvt solution  export",
      "npm run gen",
      "a#b",
      "x",
    ]);
  });

  it("ignores prose outside spans", () => {
    expect(codeSpans("plain words\n")).toEqual([]);
  });
});

describe("dvtFindings", () => {
  const dvt = (span: string): string[] => dvtFindings(context, span);

  it("accepts known commands and options", () => {
    expect(dvt("dotnet tool run dvt -- solution export <name> --out solutions/x --json")).toEqual(
      [],
    );
    expect(dvt("dvt solution export --out=value -?")).toEqual([]);
    expect(dvt("dvt solution")).toEqual([]);
    expect(dvt("dvt solution --json")).toEqual([]);
    expect(dvt("dvt -- <command> --help")).toEqual([]);
  });

  it("reports unknown commands, options and missing help", () => {
    expect(dvt("dvt nope")).toEqual(["dvt has no command nope"]);
    expect(dvt("dvt solution nope --json")).toEqual(["dvt solution has no command nope"]);
    expect(dvt("dvt solution export <name> --bogus --out x")).toEqual([
      "dvt solution export has no option --bogus",
    ]);
    expect(dvt("dvt solution --out")).toEqual(["dvt solution has no option --out"]);
    expect(dvt("dvt data")).toEqual(["dvt data has no help snapshot"]);
    expect(dvt("dvt data diff")).toEqual(["dvt data has no help snapshot"]);
    expect(dvt("dvt  nope")).toEqual(["dvt has no command nope"]);
  });
});

describe("npmFindings", () => {
  const npm = (span: string): string[] => npmFindings(context, span);

  it("accepts scripts of the root and the workspaces and npm built-ins", () => {
    for (const span of [
      "npm ci",
      "npm install x",
      "npm audit --audit-level=high",
      "npm run lint --if-present",
      "npm run gen",
      "npm test",
      "x npm test --workspace frontend",
      "npm run build:dev --workspace frontend",
      "npm test --workspace",
    ]) {
      expect(npm(span), span).toEqual([]);
    }
  });

  it("reports unknown scripts, workspaces and commands", () => {
    expect(npm("npm run nope")).toEqual(["npm script nope does not exist in the project root"]);
    expect(npm("npm run")).toEqual(["npm script  does not exist in the project root"]);
    expect(npm("npm run gen --workspace frontend")).toEqual([
      "npm script gen does not exist in frontend",
    ]);
    expect(npm("npm test --workspace pcf")).toEqual(["npm script test does not exist in pcf"]);
    expect(npm("npm exec x")).toEqual(["npm exec is not an npm command the project uses"]);
    expect(npm("npm")).toEqual(["npm  is not an npm command the project uses"]);
  });
});

describe("checkAgentDoc spans", () => {
  it("checks dvt, npm and d365tools-mcp spans only where they appear", () => {
    expect(check("`npm run gen` and `dvt solution` and `gen`")).toEqual([]);
    expect(check("`dvt nope`")).toEqual(["dvt has no command nope"]);
    expect(check("`npm run nope`")).toEqual(["npm script nope does not exist in the project root"]);
    expect(check("`dotnet tool run d365tools-mcp -- --profile dev --bogus x--y`")).toEqual([
      "d365tools-mcp has no option --bogus",
    ]);
  });

  it("checks package names", () => {
    expect(check("`@d365tools/validation/form` and `see @d365tools/nope`")).toEqual([]);
    expect(check("`@d365tools/nope` `@d365tools/v`")).toEqual([
      "package @d365tools/nope does not exist",
      "package @d365tools/v does not exist",
    ]);
  });

  it("checks snake_case names against the MCP tools and the template", () => {
    expect(check("`retrieve_multiple` `acme_setting` `foo` `foo_Bar` `x foo_bar`")).toEqual([]);
    expect(check("`foo_bar` `unknown_long_name`")).toEqual([
      "foo_bar is neither an MCP tool nor a name of the template",
      "unknown_long_name is neither an MCP tool nor a name of the template",
    ]);
  });

  it("checks paths relative to the template root and to the doc", () => {
    expect(
      check(
        [
          "`backend/Plugins` `backend/Plugins/` `backend/Plugins.Tests/Tests.csproj`",
          "`backend/Plugins/ScoreRules.cs` `../README.md` `Plugins/Plugins.csproj`",
          "`.github/workflows/` `dotnet test backend/Plugins.Tests --nologo`",
        ].join("\n"),
      ),
    ).toEqual([]);
    expect(check("`test/form.test.ts`", "frontend/AGENTS.md")).toEqual([]);
    expect(check("`backend/Missing/` `docs/x.md`")).toEqual([
      "path backend/Missing/ does not exist",
      "path docs/x.md does not exist",
    ]);
  });

  it("strips trailing punctuation from paths", () => {
    expect(check("`backend/Plugins, backend/Plugins; backend/Plugins.`")).toEqual([]);
  });

  it("skips words that are no repository paths", () => {
    const skipped = [
      "/etc/x",
      "@scope/pkg",
      "metadata/tables/<table>.json",
      "x/*.ts",
      "a=b/c",
      "https://x/y",
      "//",
      ...["bin", "obj", "dist", "out", "node_modules", "coverage", "TestResults"].map(
        (dir) => `a/${dir}/b`,
      ),
    ];
    expect(check(skipped.map((word) => `\`${word}\``).join(" "))).toEqual([]);
  });

  it("checks bare source file names anywhere in the template", () => {
    expect(
      check("`ScoreRules.cs` `ci.yml` `agents.mdc` `form.test.ts` `Data.csv` `x.json`"),
    ).toEqual([]);
    expect(check("`Nope.cs` `ab.ts` `x.yml` `y.mdc`")).toEqual([
      "file Nope.cs does not exist",
      "file ab.ts does not exist",
      "file x.yml does not exist",
      "file y.mdc does not exist",
    ]);
  });

  it("checks analyzer ids anywhere in the text", () => {
    expect(check("D365T001 and `D365T002`, D365T001 again")).toEqual([]);
    expect(check("D365T999, D365T9999 and D365T999")).toEqual(["analyzer D365T999 does not exist"]);
  });
});

describe("checkAgentDoc shape", () => {
  const shape = (file: string, text: string): string[] => checkAgentDoc(context, file, text);

  it("limits the length of each kind of doc", () => {
    const cases: [string, number][] = [
      ["AGENTS.md", 400],
      [AREA, 150],
      [".claude/skills/add/SKILL.md", 25],
      [".github/copilot-instructions.md", 12],
    ];
    for (const [file, limit] of cases) {
      const header = file.endsWith("SKILL.md") ? "name: add\nAGENTS.md\n" : "AGENTS.md\n";
      const ok = `${header}${lines(limit - header.split("\n").length + 1)}  \n\n`;
      expect(shape(file, ok), file).toEqual([]);
      expect(shape(file, `${ok}x\n`), file).toEqual([
        `${file}: has more than ${String(limit)} lines; move details into area files`,
      ]);
    }
  });

  it("requires every doc but the root one to point to AGENTS.md", () => {
    expect(shape("AGENTS.md", "rules\n")).toEqual([]);
    expect(shape(AREA, "rules\n")).toEqual([`${AREA}: does not point to AGENTS.md`]);
  });

  it("requires a skill name equal to its folder", () => {
    const skill = ".claude/skills/add-column/SKILL.md";
    expect(shape(skill, "---\nname: add-column\n---\nSee AGENTS.md\n")).toEqual([]);
    expect(shape(skill, "rename: x\nname: add-column x\nAGENTS.md\n")).toEqual([]);
    expect(shape(skill, "name: other\nAGENTS.md\n")).toEqual([
      `${skill}: skill name other must equal its folder add-column`,
    ]);
    expect(shape(skill, "rename: add-column\nAGENTS.md\n")).toEqual([
      `${skill}: skill name undefined must equal its folder add-column`,
    ]);
  });

  it("checks adapters", () => {
    expect(shape("CLAUDE.md", "@AGENTS.md\nRead `backend/AGENTS.md`.\n")).toEqual([]);
    expect(shape(".cursor/rules/agents.mdc", "Follow `AGENTS.md`.\n")).toEqual([]);
    expect(shape("CLAUDE.md", "Use @AGENTS.md\n")).toEqual([
      "CLAUDE.md: must import AGENTS.md with a line @AGENTS.md",
    ]);
  });
});

describe("adapterFindings", () => {
  it("allows only references to AGENTS.md files and folders", () => {
    expect(
      adapterFindings(".github/copilot-instructions.md", "`AGENTS.md` `.claude/skills/`"),
    ).toEqual([]);
    expect(
      adapterFindings(".github/copilot-instructions.md", "```\nAGENTS.md\n```\n`npm test`"),
    ).toEqual(["must not contain code blocks", "may only reference AGENTS.md, not npm test"]);
  });
});

describe("checkMcpConfig", () => {
  const server = (args: unknown, command = "dotnet"): string =>
    JSON.stringify({ mcpServers: { dev: { command, args } } });
  const good = [
    "tool",
    "run",
    "d365tools-mcp",
    "--",
    "--profile",
    "dev",
    "--toolsets",
    "data,metadata",
  ];
  const mcp = (text: string): string[] => checkMcpConfig(context, ".mcp.json", text);

  it("accepts a read-only server of the local tool in both shapes", () => {
    expect(mcp(server(good))).toEqual([]);
    expect(
      mcp(JSON.stringify({ servers: { dev: { type: "stdio", command: "dotnet", args: good } } })),
    ).toEqual([]);
  });

  it("reports write options, unknown options, toolsets and tools", () => {
    expect(mcp(server([...good, "--allow-write", "--allow-production-write", "--bogus"]))).toEqual([
      ".mcp.json: server dev: d365tools-mcp has no option --bogus",
      ".mcp.json: server dev: --allow-write must not be a default",
      ".mcp.json: server dev: --allow-production-write must not be a default",
    ]);
    expect(mcp(server(good.map((arg) => (arg === "data,metadata" ? "data,dev" : arg))))).toEqual([
      ".mcp.json: server dev: toolset dev does not exist",
    ]);
    expect(mcp(server(good.map((arg) => (arg === "d365tools-mcp" ? "pac" : arg))))).toEqual([
      '.mcp.json: server dev: must run a local tool with "dotnet tool run", not pac',
    ]);
    expect(mcp(server(good, "d365tools-mcp"))).toEqual([
      '.mcp.json: server dev: must run a local tool with "dotnet tool run", not d365tools-mcp',
    ]);
  });

  it("requires a profile and toolsets", () => {
    expect(mcp(server(good.filter((arg) => arg !== "--profile")))).toEqual([
      ".mcp.json: server dev: must name --profile and --toolsets",
    ]);
    expect(mcp(server(["run", "dvt", "--profile", "dev"]))).toEqual([
      ".mcp.json: server dev: must name --profile and --toolsets",
      ".mcp.json: server dev: toolset run does not exist",
    ]);
    expect(mcp(server(undefined))).toEqual([
      '.mcp.json: server dev: must run a local tool with "dotnet tool run", not ',
      ".mcp.json: server dev: must name --profile and --toolsets",
      ".mcp.json: server dev: toolset  does not exist",
    ]);
  });

  it("requires a server and no secrets", () => {
    expect(mcp("{}")).toEqual([".mcp.json: defines no server"]);
    for (const word of ["secret", "PASSWORD", "Token"]) {
      expect(
        mcp(JSON.stringify({ servers: { dev: { command: "dotnet", args: good, x: word } } })),
      ).toEqual([".mcp.json: must not hold secrets"]);
    }
  });
});

describe("isAgentDoc and requiredFiles", () => {
  it("recognizes agent docs", () => {
    for (const file of ["AGENTS.md", "pcf/AGENTS.md", ...ADAPTERS, ".claude/skills/a/SKILL.md"]) {
      expect(isAgentDoc(file), file).toBe(true);
    }
    for (const file of [
      "AGENTS.mdx",
      "README.md",
      "x/.claude/skills/a/SKILL.md",
      ".claude/skills/a/xSKILL.md",
      ".claude/skills/a/README.md",
    ]) {
      expect(isAgentDoc(file), file).toBe(false);
    }
  });

  it("lists the docs every project needs", () => {
    expect(requiredFiles()).toEqual([
      "AGENTS.md",
      "backend/AGENTS.md",
      "frontend/AGENTS.md",
      "pcf/AGENTS.md",
      "solutions/AGENTS.md",
      "configdata/AGENTS.md",
      "infra/AGENTS.md",
      "CLAUDE.md",
      ".github/copilot-instructions.md",
      ".cursor/rules/agents.mdc",
      ...MCP_CONFIGS,
    ]);
  });
});

describe("checkTemplateDocs", () => {
  it("checks the docs and configurations that exist and reports missing ones", async () => {
    const files = new Set(["AGENTS.md", "pcf/AGENTS.md", ".mcp.json", "README.md"]);
    const texts: Record<string, string> = {
      "AGENTS.md": "`npm run nope`\n",
      "pcf/AGENTS.md": "AGENTS.md\n",
      ".mcp.json": "{}",
    };
    const read = (file: string): Promise<string> => Promise.resolve(texts[file] ?? "");

    expect(await checkTemplateDocs({ ...context, files }, read)).toEqual([
      ...requiredFiles()
        .filter((file) => !files.has(file))
        .map((file) => `${file}: missing`),
      "AGENTS.md: npm script nope does not exist in the project root",
      ".mcp.json: defines no server",
    ]);
  });
});

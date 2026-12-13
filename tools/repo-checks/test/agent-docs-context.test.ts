// SPDX-License-Identifier: AGPL-3.0-only
import { mkdir, mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { describe, expect, it } from "vitest";
import {
  checkAgentDocs,
  loadAgentDocsContext,
  parseAnalyzerIds,
  parseHelp,
  parseMcpReadme,
  section,
} from "../src/agent-docs-context.ts";

const root = join(import.meta.dirname, "..", "..", "..");

describe("section", () => {
  it("returns the lines after the title up to a blank line", () => {
    expect(section("Usage:\n  a\n  b\n\n  c", "Usage")).toEqual(["  a", "  b"]);
    expect(section("x\nOptions:\n  a\n  b", "Options")).toEqual(["  a", "  b"]);
    expect(section("Options:\n\n  a", "Options")).toEqual([]);
    expect(section("Options:\n  a\n   \n  b", "Options")).toEqual(["  a"]);
    expect(section("x\n  a", "Options")).toEqual([]);
  });
});

describe("parseHelp", () => {
  it("reads the command path, the subcommands and the options with their aliases", () => {
    const text = [
      "Description:",
      "  Pack it.",
      "",
      "Usage:",
      "  dvt solution  export <solution> [options]",
      "",
      "Options:",
      "  --lock-owner <lock-owner>  The owner, --other-option.",
      "  -?, -h, --help             Show help",
      "  --check  Report only",
      "",
      "Commands:",
      "  normalize <folder>   Normalize.",
      "  version              Set it.",
    ].join("\n");

    const parsed = parseHelp(text);

    expect(parsed.path).toBe("solution export");
    expect([...parsed.help.commands]).toEqual(["normalize", "version"]);
    expect([...parsed.help.options]).toEqual(["--lock-owner", "-?", "-h", "--help", "--check"]);
  });

  it("reads the root usage and texts without sections", () => {
    expect(parseHelp("Usage:\n  dvt [command] [options]\n").path).toBe("");
    expect(parseHelp("nothing here").path).toBe("");
  });
});

describe("parseMcpReadme", () => {
  it("reads the option rows and the toolsets", () => {
    const text = [
      "| `--profile <name>` | (required) | Connection profile. |",
      "| `--toolsets <list>` | `data` | Enabled toolsets: `data`, `dev_x`. | `other` |",
      "text | `--not-an-option` |",
      "| `-x` |",
    ].join("\n");

    expect(parseMcpReadme(text)).toEqual({
      options: new Set(["--profile", "--toolsets"]),
      toolsets: new Set(["data", "dev_x"]),
    });
    expect(parseMcpReadme("none")).toEqual({ options: new Set(), toolsets: new Set() });
  });
});

describe("parseAnalyzerIds", () => {
  it("reads the rule ids of the release tables", () => {
    const text =
      "Rule ID | Category\nD365T001 | Dataverse | Error\nD365T0123 | x\nsee D365T002 | x\nD365T003 | y";

    expect(parseAnalyzerIds(text)).toEqual(["D365T001", "D365T003"]);
  });
});

describe("the repository", () => {
  it("loads what a project made from the template has", async () => {
    const context = await loadAgentDocsContext(root);

    expect(context.files).toContain("AGENTS.md");
    expect(context.files).toContain("backend/Plugins/Plugins.csproj");
    expect(context.files).toContain("package.json");
    expect(context.files).toContain("Directory.Build.props");
    expect(context.files).toContain("global.json");
    expect(context.scripts.get("")).toEqual(
      new Set(["typecheck", "test", "build", "gen", "gen:check"]),
    );
    expect(context.scripts.get("frontend")).toContain("build:dev");
    expect(context.scripts.get("pcf")).toContain("build");
    expect(context.dvt.get("")?.commands).toContain("solution");
    expect(context.dvt.get("solution export")?.options).toContain("--out");
    expect(context.dvt.get("new custom-api")?.options).toContain("--display-name");
    expect(context.dvt.get("auth profile")?.commands).toContain("add");
    expect(context.analyzers).toEqual(
      new Set(Array.from({ length: 15 }, (_, i) => `D365T${String(i + 1).padStart(3, "0")}`)),
    );
    expect(context.mcpTools).toContain("retrieve_multiple");
    expect(context.mcpTools).not.toContain("retrieve_multiple.json");
    expect(context.mcpOptions).toContain("--allow-write");
    expect(context.mcpToolsets).toEqual(
      new Set(["data", "metadata", "dev", "customizing", "screenshots"]),
    );
    expect(context.toolCommands).toEqual(new Set(["dvt", "d365tools-mcp", "pac"]));
    expect(context.packages).toContain("@d365tools/validation");
    expect(context.corpus.some((text) => text.includes("acme_setting"))).toBe(true);
  });

  it("has template agent docs without drift", async () => {
    expect(await checkAgentDocs(root)).toEqual([]);
  });
});

describe("loadAgentDocsContext", () => {
  const files: Record<string, string> = {
    "templates/dataverse-project/AGENTS.md": "Golden rules\n",
    "templates/dataverse-project/.mcp.json": "{}\n",
    "templates/dataverse-project/README.md": "acme_setting\n",
    "templates/dataverse-project/backend/bin/x.dll": "binary\n",
    "templates/dataverse-project/frontend/package.json": JSON.stringify({
      scripts: { build: "x" },
    }),
    "templates/dataverse-project/pcf/package.json": JSON.stringify({}),
    "templates/dataverse-project/.config/dotnet-tools.json": JSON.stringify({
      tools: { a: { commands: ["dvt"] }, b: { commands: ["pac", "other"] } },
    }),
    "templates/packaging/overlay/package.json": JSON.stringify({
      workspaces: ["frontend", "pcf"],
      scripts: { test: "x" },
    }),
    "templates/packaging/overlay/.github/x.yml": "x\n",
    "tests/tools/D365Tools.Cli.Tests/Snapshots/root.txt":
      "Usage:\n  dvt [command]\n\nCommands:\n  gen  Run.\n",
    "tests/tools/D365Tools.Cli.Tests/Snapshots/gen.txt":
      "Usage:\n  dvt gen [options]\n\nOptions:\n  --check  Check.\n",
    "src/runtime/dotnet/D365Tools.Analyzers/AnalyzerReleases.Shipped.md": "D365T001 | x\n",
    "src/runtime/dotnet/D365Tools.Analyzers/AnalyzerReleases.Unshipped.md": "D365T002 | x\n",
    "src/tools/D365Tools.Mcp/README.md": "| `--profile <n>` | Enabled toolsets: `data`. |\n",
    "src/tools/D365Tools.Mcp/Tools/Definitions/whoami.json": "{}\n",
    "src/runtime/ts/a/package.json": JSON.stringify({ name: "@d365tools/a" }),
    "src/testing/ts/b/package.json": JSON.stringify({ name: "@d365tools/b" }),
  };

  it("reads everything from the repository files, without build output", async () => {
    const fixture = await mkdtemp(join(tmpdir(), "agent-docs-"));
    try {
      for (const [file, content] of Object.entries(files)) {
        await mkdir(dirname(join(fixture, file)), { recursive: true });
        await writeFile(join(fixture, file), content);
      }

      const context = await loadAgentDocsContext(fixture);

      expect(context.files).toEqual(
        new Set([
          "AGENTS.md",
          ".mcp.json",
          "README.md",
          "frontend/package.json",
          "pcf/package.json",
          ".config/dotnet-tools.json",
          "package.json",
          ".github/x.yml",
          "tsconfig.base.json",
          "global.json",
          "nuget.config",
          ".editorconfig",
        ]),
      );
      expect(context.scripts).toEqual(
        new Map([
          ["", new Set(["test"])],
          ["frontend", new Set(["build"])],
          ["pcf", new Set()],
        ]),
      );
      expect(context.dvt).toEqual(
        new Map([
          ["", { commands: new Set(["gen"]), options: new Set() }],
          ["gen", { commands: new Set(), options: new Set(["--check"]) }],
        ]),
      );
      expect(context.analyzers).toEqual(new Set(["D365T001", "D365T002"]));
      expect(context.mcpTools).toEqual(new Set(["whoami"]));
      expect(context.mcpOptions).toEqual(new Set(["--profile"]));
      expect(context.mcpToolsets).toEqual(new Set(["data"]));
      expect(context.toolCommands).toEqual(new Set(["dvt", "pac", "other"]));
      expect(context.packages).toEqual(new Set(["@d365tools/a", "@d365tools/b"]));
      expect([...context.corpus].sort()).toEqual(
        [
          "acme_setting\n",
          files["templates/dataverse-project/frontend/package.json"],
          files["templates/dataverse-project/pcf/package.json"],
          files["templates/dataverse-project/.config/dotnet-tools.json"],
        ].sort(),
      );
    } finally {
      await rm(fixture, { recursive: true, force: true });
    }
  });
});

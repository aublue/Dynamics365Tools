# 58. Instructions for AI coding agents in the project template

- Status: Accepted
- Date: 2026-12-13

## Context

Teams build projects from `templates/dataverse-project` with AI coding agents (Claude Code, GitHub Copilot, Cursor,
Codex). Without instructions an agent writes late-bound code, edits generated files, changes Test or Production, or
skips the gates. Each tool reads its own file, and copies of the same rules in several files drift apart, as do
commands and paths that the instructions name.

## Decision

- **Single source `AGENTS.md`** (the cross-tool convention that Codex, Copilot, Cursor and others read natively) at the
  template root: project map, golden rules, definition of done with exact commands, short playbooks and a "never do"
  list, at most 400 non-blank lines. Area details go into one `AGENTS.md` per area (`backend`, `frontend`, `pcf`,
  `solutions`, `configdata`, `infra`, at most 150 lines each), which agents read before working there.
- **Thin adapters** that hold no rules: `CLAUDE.md` imports `@AGENTS.md`; `.github/copilot-instructions.md` and
  `.cursor/rules/agents.mdc` (the current Cursor rule format, `alwaysApply: true`; the legacy `.cursorrules` is not
  used) only point to it.
- **Skills:** four thin Claude Code skills in `.claude/skills/` (`add-column`, `add-plugin`, `export-dev-changes`,
  `change-config-data`) that only order the steps of a playbook and point to `AGENTS.md`. No separate Copilot prompt
  files, to keep one source.
- **MCP wiring:** `D365Tools.Mcp.Host` (`d365tools-mcp`) becomes a local tool in the template's
  `.config/dotnet-tools.json`; the pack step pins every `d365tools.*` tool to the package version.
  `.mcp.json` (Claude Code), `.vscode/mcp.json` (VS Code and Copilot) and `.cursor/mcp.json` run
  `dotnet tool run d365tools-mcp -- --profile dev --toolsets data,metadata,dev,customizing`: read-only, the profile
  name is the only placeholder, no secrets. Writes need `--allow-write` and the confirmation flow of ADR 0044.
- **Content rules:** project-neutral and derived from the binding ADRs (early-bound only, registration attributes and
  the generated check, analyzers D365T001 to D365T015, unified validation, i18n and error keys, repo-first ALM,
  managed downstream, Dev-only writes under the deployment lock, configuration data in CMT format with the deletion
  list). Gates the template does not wire yet (mutation testing, the complexity limit) are stated as rules, not as
  commands.
- **Drift check:** `tools/repo-checks/src/agent-docs.ts` parses the code spans of every agent doc and checks `dvt`
  commands and options against the CLI help snapshots, npm scripts against the packed root `package.json` and the
  workspaces, `d365tools-mcp` options, toolsets and tool names against the MCP server README and tool definitions,
  analyzer ids against the release tracking files, `@d365tools/*` names against the npm packages, and paths against
  the packed template (relative to the root or to the doc; placeholders, globs and build output are skipped). It also
  checks the line limits, that adapters only reference `AGENTS.md`, and the MCP configurations (local tool, known
  options and toolsets, no write options, no secrets). It runs as a unit test, so it is part of `check:fast` and
  `check:full`, like the workflow lint of ADR 0049.
- The Stryker sandbox keeps `templates/*/backend/*/Generated/**`, which the docs reference.

## Consequences

- A renamed command, option, script or path breaks the build until the agent docs follow.
- `CLAUDE.md` and `.claude/` are added to git explicitly where local ignore rules cover these names.
- The template's root `package.json` has no lint or format script yet, so the docs call `npm run lint --if-present`.

## Revisit when

- The template ships Stryker, the CA1502 complexity configuration or an ESLint setup: turn those rules into commands.
- The forms MCP tools or a schema tool exist: update the playbooks that send the user to the maker portal.
- A tool stops reading `AGENTS.md` natively or a new tool needs its own adapter.

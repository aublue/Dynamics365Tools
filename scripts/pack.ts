// SPDX-License-Identifier: AGPL-3.0-only
import { exitCode, formatText, runPack, runPackSmoke } from "../tools/repo-checks/src/index.ts";

// `pack:all` packs everything into artifacts/packages; `pack:smoke` packs and then builds and tests a project
// created from the template against those packages (docs/adr/0051). Nothing is published.
const root = new URL("..", import.meta.url).pathname;
const smoke = process.argv.includes("smoke");
const result = smoke ? await runPackSmoke(root) : await runPack(root);
process.stdout.write(`${formatText(result, smoke ? "pack:smoke" : "pack:all")}\n`);
process.exitCode = exitCode(result);

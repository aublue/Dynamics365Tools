// SPDX-License-Identifier: AGPL-3.0-only
import { exitCode, formatText, runSbom } from "../tools/repo-checks/src/index.ts";

const root = new URL("..", import.meta.url).pathname;
const result = await runSbom(root);
process.stdout.write(`${formatText(result, "sbom")}\n`);
process.exitCode = exitCode(result);

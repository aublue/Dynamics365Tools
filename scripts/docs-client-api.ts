// SPDX-License-Identifier: AGPL-3.0-only
import { COVERAGE_MARKDOWN, writeClientApiCoverage } from "../tools/repo-checks/src/index.ts";

const root = new URL("..", import.meta.url).pathname;
await writeClientApiCoverage(root);
process.stdout.write(`Wrote ${COVERAGE_MARKDOWN}\n`);

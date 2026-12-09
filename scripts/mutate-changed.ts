// SPDX-License-Identifier: AGPL-3.0-only
import { runMutateChanged } from "../tools/repo-checks/src/index.ts";

const root = new URL("..", import.meta.url).pathname;
process.exitCode = await runMutateChanged(root, {
  env: process.env,
  write: (text) => process.stdout.write(`${text}\n`),
});

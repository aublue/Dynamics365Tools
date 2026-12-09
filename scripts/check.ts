// SPDX-License-Identifier: AGPL-3.0-only
import { main } from "../tools/repo-checks/src/index.ts";

const root = new URL("..", import.meta.url).pathname;
process.exitCode = await main(process.argv.slice(2), root, {
  write: (text) => process.stdout.write(`${text}\n`),
});

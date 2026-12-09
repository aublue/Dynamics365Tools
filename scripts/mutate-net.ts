// SPDX-License-Identifier: AGPL-3.0-only
import {
  changedCsFiles,
  formatText,
  gitIn,
  runSteps,
  strykerNetSteps,
} from "../tools/repo-checks/src/index.ts";

const root = new URL("..", import.meta.url).pathname.replace(/\/$/, "");
const explicit = process.argv.slice(2);
const files = explicit.length > 0 ? explicit : await changedCsFiles(gitIn(root));
const steps = await strykerNetSteps(root, files);
if (steps.length === 0) {
  process.stdout.write("mutate:net: no changed production C# files.\n");
} else {
  const result = await runSteps(steps);
  process.stdout.write(`${formatText(result, "mutate:net")}\n`);
  process.exitCode = result.steps.every((step) => step.ok) ? 0 : 1;
}

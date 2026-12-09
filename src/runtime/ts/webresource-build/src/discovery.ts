// SPDX-License-Identifier: MIT
import { globSync } from "node:fs";
import { describeForm, type FormDescriptor } from "./naming.ts";

/** Default pattern for form entry points, relative to the project root. */
export const DEFAULT_ENTRIES_GLOB = "forms/**/*.entry.ts";

/** Finds all form entry points below `root` and describes them, sorted by web resource name. */
export function discoverForms(
  root: string,
  publisherPrefix: string,
  pattern: string,
): FormDescriptor[] {
  const forms = globSync(pattern, { cwd: root })
    .map((file) => describeForm(file, publisherPrefix))
    .sort((a, b) => a.webResourceName.localeCompare(b.webResourceName, "en"));
  const seen = new Map<string, string>();
  for (const form of forms) {
    const other = seen.get(form.webResourceName);
    if (other !== undefined) {
      throw new Error(
        `Entry points "${other}" and "${form.entryFile}" both produce the web resource "${form.webResourceName}".`,
      );
    }
    seen.set(form.webResourceName, form.entryFile);
  }
  return forms;
}

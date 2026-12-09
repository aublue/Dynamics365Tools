// SPDX-License-Identifier: MIT
import { posix } from "node:path";

/** Suffix of a form entry point file. */
export const ENTRY_SUFFIX = ".entry.ts";
/** Name of the function an entry point exports and the form editor registers. */
export const ENTRY_FUNCTION = "onLoad";

const PREFIX_PATTERN = /^[a-z][a-z0-9]{1,7}$/;
const ENTITY_PATTERN = /^[a-z_][a-z0-9_]*$/;
const FORM_PATTERN = /^[A-Za-z_$][A-Za-z0-9_$]*$/;

/**
 * Where a form entry point ends up and how the form editor addresses it. All values derive from
 * the entry point's file path and the publisher prefix, so they are predictable.
 */
export interface FormDescriptor {
  /** Entry point file, relative to the project root, with forward slashes. */
  readonly entryFile: string;
  /** Logical name of the table: the name of the folder that contains the entry point. */
  readonly entity: string;
  /** Name of the form: the entry point file name without `.entry.ts`. */
  readonly formName: string;
  /** Name of the web resource in Dataverse, `<prefix>_/forms/<entity>/<FormName>.js`. */
  readonly webResourceName: string;
  /** Name of the webpack entry (the web resource name without `.js`). */
  readonly entryName: string;
  /** Path of the global namespace object, `[prefix, "forms", entity, FormName]`. */
  readonly namespace: readonly string[];
  /** Function name to enter in the form editor, `<prefix>.forms.<entity>.<FormName>.onLoad`. */
  readonly functionName: string;
}

/** Throws if the publisher prefix cannot be used as web resource folder and namespace root. */
export function assertPublisherPrefix(prefix: string): void {
  if (!PREFIX_PATTERN.test(prefix)) {
    throw new Error(
      `Invalid publisher prefix "${prefix}": use 2 to 8 lowercase letters or digits, starting with a letter.`,
    );
  }
}

/** Describes the form behind the entry point `entryFile` (relative to the project root). */
export function describeForm(entryFile: string, publisherPrefix: string): FormDescriptor {
  assertPublisherPrefix(publisherPrefix);
  const file = entryFile.split("\\").join("/");
  const entity = posix.basename(posix.dirname(file));
  const formName = posix.basename(file, ENTRY_SUFFIX);
  if (!file.endsWith(ENTRY_SUFFIX) || !FORM_PATTERN.test(formName)) {
    throw new Error(
      `Invalid entry point "${file}": expected a file named <FormName>${ENTRY_SUFFIX} with a valid identifier as form name.`,
    );
  }
  if (!ENTITY_PATTERN.test(entity)) {
    throw new Error(
      `Invalid table folder "${entity}" for entry point "${file}": use the lowercase logical name of the table.`,
    );
  }
  const namespace = [publisherPrefix, "forms", entity, formName];
  const entryName = `${publisherPrefix}_/forms/${entity}/${formName}`;
  return {
    entryFile: file,
    entity,
    formName,
    webResourceName: `${entryName}.js`,
    entryName,
    namespace,
    functionName: [...namespace, ENTRY_FUNCTION].join("."),
  };
}

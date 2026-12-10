// SPDX-License-Identifier: MIT
import { posix, relative, sep } from "node:path";
import type { Compilation, Module } from "webpack";
import type { FormDescriptor } from "./naming.ts";

/** Suffix of the files that count as form scripts in the registration summary. */
export const SCRIPT_SUFFIX = ".script.ts";

/** A built form: its description, the output size and the project files bundled into it. */
export interface FormAsset {
  readonly form: FormDescriptor;
  readonly sizeBytes: number;
  readonly resources: readonly string[];
}

interface MaybeConcatenated {
  readonly resource?: unknown;
  readonly modules?: Iterable<MaybeConcatenated>;
}

/** Source files behind a module, including the ones merged into a concatenated module. */
export function moduleResources(module: MaybeConcatenated): string[] {
  const own =
    typeof module.resource === "string" ? [module.resource.split("?").slice(0, 1).join("")] : [];
  const merged = [...(module.modules ?? [])].flatMap(moduleResources);
  return [...own, ...merged];
}

/** The form scripts among `resources` as sorted project-relative paths with forward slashes. */
export function scriptFiles(resources: Iterable<string>, root: string): string[] {
  const files = [...resources]
    .filter((resource) => resource.endsWith(SCRIPT_SUFFIX))
    .map((resource) => relative(root, resource).split(sep).join(posix.sep));
  return [...new Set(files)].sort((a, b) => a.localeCompare(b, "en"));
}

/** Pairs every form entry of the compilation with its output file size and bundled files. */
export function collectFormAssets(
  compilation: Compilation,
  forms: ReadonlyMap<string, FormDescriptor>,
): FormAsset[] {
  const assets: FormAsset[] = [];
  for (const [name, entrypoint] of compilation.entrypoints) {
    const form = forms.get(name);
    const chunk = entrypoint.getEntrypointChunk();
    const asset = [...chunk.files]
      .filter((file) => file.endsWith(".js"))
      .map((file) => compilation.getAsset(file))
      .find((candidate) => candidate !== undefined);
    if (form !== undefined && asset !== undefined) {
      const modules: Iterable<Module> = compilation.chunkGraph.getChunkModulesIterable(chunk);
      const resources = [...modules].flatMap((module) =>
        moduleResources(module as unknown as MaybeConcatenated),
      );
      assets.push({ form, sizeBytes: asset.source.size(), resources });
    }
  }
  return assets.sort((a, b) => a.form.webResourceName.localeCompare(b.form.webResourceName, "en"));
}

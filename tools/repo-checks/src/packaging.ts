// SPDX-License-Identifier: AGPL-3.0-only

/**
 * Pure transformations behind `npm run pack:all` (docs/adr/0051): the version from `Directory.Build.props`, the
 * publish manifests of the npm packages, and the rewrite of the project template from repository sources to
 * package references.
 */

export type Dependencies = Readonly<Record<string, string>>;
export type Manifest = Readonly<Record<string, unknown>>;

export const OWN_SCOPE = "@d365tools/";
export const CLI_TOOL = "d365tools.cli";
const OWN_TOOL_PREFIX = "d365tools.";
const SEMVER = /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$/;
const DEPENDENCY_FIELDS = ["dependencies", "peerDependencies", "optionalDependencies"];
const TEMPLATE_DEPENDENCY_FIELDS = [...DEPENDENCY_FIELDS, "devDependencies"];
const DROPPED_ON_PUBLISH: ReadonlySet<string> = new Set(["scripts", "devDependencies"]);

/** The package version: `<VersionPrefix>` of `Directory.Build.props`, which must be SemVer. */
export function versionFromProps(xml: string): string {
  const version = /<VersionPrefix>([^<]*)<\/VersionPrefix>/.exec(xml)?.[1] ?? "";
  if (!SEMVER.test(version)) {
    throw new Error(`Directory.Build.props: VersionPrefix "${version}" is not a SemVer version`);
  }
  return version;
}

/** Versions of `Directory.Packages.props`, for the `{{nuget:Id}}` placeholders of the template overlay. */
export function nugetVersions(xml: string): Map<string, string> {
  const versions = new Map<string, string>();
  for (const [, id, version] of xml.matchAll(
    /<PackageVersion\s+Include="([^"]+)"\s+Version="([^"]+)"/g,
  )) {
    versions.set(String(id), String(version));
  }
  return versions;
}

const START = "<!-- @pack-replace";
const COMMENT_END = "-->";
const END = "<!-- @pack-end -->";
type Mode = "copy" | "replacement" | "source";
/** In each mode, the marker line that ends it and the mode that follows. */
const TRANSITIONS: Readonly<Record<Mode, readonly [string, Mode]>> = {
  copy: [START, "replacement"],
  replacement: [COMMENT_END, "source"],
  source: [END, "copy"],
};
const BLOCK_MARKERS: ReadonlySet<string> = new Set([START, END]);

/**
 * Swaps every block of repository references for the package references commented out above it:
 *
 * ```xml
 * <!-- @pack-replace
 * (package references)
 * -->
 * (repository references)
 * <!-- @pack-end -->
 * ```
 *
 * Markers are whole lines. Unbalanced markers are an error, so a half-converted file never ships.
 */
export function applyPackReplacements(text: string, file: string): string {
  const kept: string[] = [];
  let mode: Mode = "copy";
  for (const line of text.split("\n")) {
    const [marker, next]: readonly [string, Mode] = TRANSITIONS[mode];
    const trimmed = line.trim();
    if (trimmed === marker) {
      mode = next;
    } else if (BLOCK_MARKERS.has(trimmed)) {
      throw new Error(`${file}: unbalanced @pack-replace/@pack-end markers`);
    } else if (mode !== "source") {
      kept.push(line);
    }
  }
  if (mode !== "copy") {
    throw new Error(`${file}: unbalanced @pack-replace/@pack-end markers`);
  }
  return kept.join("\n");
}

const levelsOf = (dir: string): number => (dir === "" ? 0 : dir.split("/").length);

/**
 * Points relative references to repository-root files (for example `../../../tsconfig.base.json` from
 * `frontend/tsconfig.json`) at the copy in the root of the packed template. `depth` is the number of folders between
 * the repository root and the template root; `dir` is the file's folder relative to the template root.
 */
export function rehomeRootFiles(
  text: string,
  dir: string,
  depth: number,
  names: readonly string[],
): string {
  const levels = levelsOf(dir);
  const prefix = levels === 0 ? "./" : "../".repeat(levels);
  const up = "../".repeat(levels + depth);
  const targets = new Map(names.map((name) => [up + name, prefix + name]));
  return text.replace(/[\w./-]+/g, (token) => targets.get(token) ?? token);
}

/** Relative paths in `text` that leave the template root when resolved from `dir` (relative to that root). */
export function findEscapingPaths(text: string, dir: string): string[] {
  const levels = levelsOf(dir);
  return [...text.matchAll(/((?:\.\.[\\/])+)\S*/g)]
    .filter(([, ups]) => String(ups).length / 3 > levels)
    .map(([path]) => path);
}

/**
 * Removes `"$schema"` lines whose relative path leaves the template root (the repository's JSON schemas are not part
 * of the template package). Other lines stay as they are.
 */
export function dropEscapingSchema(text: string, dir: string): string {
  return text
    .split("\n")
    .filter(
      (line) => !(line.trim().startsWith('"$schema":') && findEscapingPaths(line, dir).length > 0),
    )
    .join("\n");
}

/** Replaces `{{version}}` and `{{nuget:Id}}`; an unknown NuGet id is an error. */
export function fillPlaceholders(
  text: string,
  version: string,
  nuget: ReadonlyMap<string, string>,
  file: string,
): string {
  return text
    .replaceAll("{{version}}", version)
    .replace(/\{\{nuget:([^}]+)\}\}/g, (_match, id: string) => {
      const resolved = nuget.get(id);
      if (resolved === undefined) {
        throw new Error(`${file}: no version for NuGet package ${id} in Directory.Packages.props`);
      }
      return resolved;
    });
}

/**
 * Replaces `*` ranges: own packages (`@d365tools/*`) get `version`, others the exact version from `pins` (the
 * repository's root devDependencies). Other ranges stay as they are.
 */
export function pinDependencies(
  dependencies: Dependencies,
  version: string,
  pins: Dependencies,
): Record<string, string> {
  return Object.fromEntries(
    Object.entries(dependencies).map(([name, range]) => {
      if (range !== "*") {
        return [name, range];
      }
      const pinned = name.startsWith(OWN_SCOPE) ? version : pins[name];
      if (pinned === undefined) {
        throw new Error(`${name}: "*" range without a pinned version in the root package.json`);
      }
      return [name, pinned];
    }),
  );
}

function mapDependencyFields(
  manifest: Manifest,
  fields: readonly string[],
  map: (dependencies: Dependencies) => Record<string, string>,
): Record<string, Record<string, string>> {
  return Object.fromEntries(
    fields
      .filter((field) => field in manifest)
      .map((field) => [field, map(manifest[field] as Dependencies)]),
  );
}

/** A `package.json` of the template with `*` ranges pinned (see {@link pinDependencies}). */
export function templateManifest(
  manifest: Manifest,
  version: string,
  pins: Dependencies,
): Manifest {
  return {
    ...manifest,
    ...mapDependencyFields(manifest, TEMPLATE_DEPENDENCY_FIELDS, (dependencies) =>
      pinDependencies(dependencies, version, pins),
    ),
  };
}

function distExport(target: unknown): { types: string; default: string } {
  const path = /^\.\/src\/(.+)\.ts$/.exec(String(target))?.[1];
  if (path === undefined) {
    throw new Error(`export target ${JSON.stringify(target)} is not a ./src/**/*.ts file`);
  }
  return { types: `./dist/${path}.d.ts`, default: `./dist/${path}.js` };
}

/**
 * The manifest that is published for a runtime or testing package: source exports become `dist` exports with
 * types, `*` ranges of own packages become `version`, scripts and devDependencies are dropped, and npm publishes
 * with provenance. The license must be `license` (MIT for every published package).
 */
export function publishManifest(manifest: Manifest, version: string, license: string): Manifest {
  if (manifest["license"] !== license) {
    throw new Error(`${String(manifest["name"])}: license must be ${license}`);
  }
  const exports = Object.fromEntries(
    Object.entries(manifest["exports"] as Record<string, unknown>).map(([path, target]) => [
      path,
      distExport(target),
    ]),
  );
  const kept = Object.fromEntries(
    Object.entries(manifest).filter(([key]) => !DROPPED_ON_PUBLISH.has(key)),
  );
  return {
    ...kept,
    version,
    exports,
    types: exports["."]?.types,
    files: ["dist"],
    ...mapDependencyFields(kept, DEPENDENCY_FIELDS, (d) => pinDependencies(d, version, {})),
    publishConfig: { access: "public", provenance: true },
  };
}

/** Points own dependencies of a template manifest at local tarballs (`file:`), for the offline smoke test. */
export function localTarballManifest(manifest: Manifest, tarballs: Dependencies): Manifest {
  return {
    ...manifest,
    ...mapDependencyFields(manifest, TEMPLATE_DEPENDENCY_FIELDS, (dependencies) =>
      Object.fromEntries(
        Object.entries(dependencies).map(([name, range]) => [name, tarballs[name] ?? range]),
      ),
    ),
  };
}

/** File name stem of a package: `@d365tools/di` is `d365tools-di`. */
export function fileStem(name: string): string {
  return name.replace(/^@/, "").replace("/", "-");
}

/** The npm tarball name of a package: `@d365tools/di` 0.1.0 is `d365tools-di-0.1.0.tgz`. */
export function tarballName(name: string, version: string): string {
  return `${fileStem(name)}-${version}.tgz`;
}

/**
 * Pins the own tools of a `.config/dotnet-tools.json` (`d365tools.cli` for `dvt`, which must be present, and any other
 * `d365tools.*` tool such as the MCP server) to `version`; other tools keep their version.
 */
export function toolManifest(manifest: Manifest, version: string): Manifest {
  const tools = manifest["tools"] as Record<string, Record<string, unknown>>;
  if (tools[CLI_TOOL] === undefined) {
    throw new Error(`.config/dotnet-tools.json: tool ${CLI_TOOL} is missing`);
  }
  const pinned = Object.entries(tools).map(([name, tool]) =>
    name.startsWith(OWN_TOOL_PREFIX) ? [name, { ...tool, version }] : [name, tool],
  );
  return { ...manifest, tools: Object.fromEntries(pinned) };
}

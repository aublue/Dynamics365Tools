// SPDX-License-Identifier: AGPL-3.0-only
import { readFile, readdir } from "node:fs/promises";
import { homedir } from "node:os";
import { dirname, join, posix } from "node:path";
import type { Area, Dependency } from "./license-matrix.ts";

const MIT_PREFIXES = ["src/runtime/", "src/testing/", "templates/"];

/** Area of a project directory (repo-relative). Tests are dev-only; everything outside the MIT folders is AGPL. */
export function areaOfPath(path: string): Area {
  const normalized = `${path.replaceAll("\\", "/").replace(/\/$/, "")}/`;
  if (normalized.startsWith("tests/")) {
    return "dev-only";
  }
  return MIT_PREFIXES.some((prefix) => normalized.startsWith(prefix)) ? "mit-parts" : "agpl-parts";
}

// ---------------------------------------------------------------- npm

interface LockEntry {
  name?: string;
  version?: string;
  license?: string | string[];
  link?: boolean;
  dependencies?: Record<string, string>;
  optionalDependencies?: Record<string, string>;
  peerDependencies?: Record<string, string>;
  devDependencies?: Record<string, string>;
}

const NM = "node_modules/";

function packageName(key: string): string {
  return key.slice(key.lastIndexOf(NM) + NM.length);
}

type Lock = Record<string, LockEntry>;

/** A package of the lock file together with its lock key. */
type Located = readonly [key: string, entry: LockEntry];

/** Node resolution inside the lock file: nearest `node_modules/<name>` walking up from `from`. */
function resolveKey(lock: Lock, from: string, name: string): Located | undefined {
  let base = from;
  for (;;) {
    const key = base === "" ? `${NM}${name}` : `${base}/${NM}${name}`;
    const entry = lock[key];
    if (entry !== undefined) {
      return [key, entry];
    }
    if (base === "") {
      return undefined;
    }
    base = base.slice(0, Math.max(base.lastIndexOf(`/${NM}`), 0));
  }
}

function licenseText(license: string | string[] | undefined): string | undefined {
  return Array.isArray(license) ? `(${license.join(" OR ")})` : license;
}

function productionNames(entry: LockEntry): string[] {
  return Object.keys({
    ...entry.dependencies,
    ...entry.optionalDependencies,
    ...entry.peerDependencies,
  });
}

/** Walks the dependency graph from `start`, recording which areas reach each package. */
function markAreas(
  lock: Lock,
  areas: Map<string, Set<Area>>,
  start: Located,
  startArea: Area,
): void {
  const stack: [Located, Area][] = [[start, startArea]];
  const seen = new Set<string>();
  for (let item = stack.pop(); item !== undefined; item = stack.pop()) {
    const [[key, entry], area] = item;
    if (seen.has(`${key}|${area}`)) {
      continue;
    }
    seen.add(`${key}|${area}`);
    areas.set(key, (areas.get(key) ?? new Set<Area>()).add(area));
    for (const name of productionNames(entry)) {
      const child = resolveKey(lock, key, name);
      if (child !== undefined) {
        stack.push([child, area]);
      }
    }
  }
}

function workspaceArea(key: string, entry: LockEntry, buildTooling: readonly string[]): Area {
  if (key === "" || buildTooling.some((name) => name === entry.name)) {
    return "dev-only";
  }
  return areaOfPath(key);
}

/** Direct dependencies of the root and the workspaces, each with the area that uses them. */
function directDependencies(
  lock: Lock,
  buildTooling: readonly string[],
): { from: string; names: string[]; area: Area }[] {
  return Object.entries(lock)
    .filter(([key]) => !key.includes(NM))
    .flatMap(([key, entry]) => [
      {
        from: key,
        names: productionNames(entry),
        area: workspaceArea(key, entry, buildTooling),
      },
      { from: key, names: Object.keys(entry.devDependencies ?? {}), area: "dev-only" as const },
    ]);
}

/** Third-party npm packages from `package-lock.json`, with the areas that use them. */
export function collectNpm(lockText: string, buildTooling: readonly string[]): Dependency[] {
  const lock = (JSON.parse(lockText) as { packages: Lock }).packages;
  const areas = new Map<string, Set<Area>>();
  for (const { from, names, area } of directDependencies(lock, buildTooling)) {
    for (const name of names) {
      const child = resolveKey(lock, from, name);
      if (child !== undefined) {
        markAreas(lock, areas, child, area);
      }
    }
  }
  return mergeDependencies(
    Object.entries(lock)
      .filter(([key, entry]) => key.includes(NM) && entry.link !== true)
      .map(([key, entry]) => ({
        ecosystem: "npm" as const,
        name: packageName(key),
        version: entry.version ?? "?",
        license: licenseText(entry.license),
        areas: areas.get(key) ?? new Set<Area>(["dev-only"]),
      })),
  );
}

// ---------------------------------------------------------------- NuGet

interface NuGetLock {
  dependencies: Record<
    string,
    Record<string, { type: string; resolved?: string; dependencies?: Record<string, string> }>
  >;
}

export function nugetCacheDir(): string {
  return process.env["NUGET_PACKAGES"] ?? join(homedir(), ".nuget", "packages");
}

/** Reads the license expression from a cached nuspec. `undefined`: only a URL or a file is declared. */
export function parseNuspecLicense(nuspec: string | undefined): string | undefined {
  const expression = /(?<=<license\s+type="expression"\s*>)[^<]+(?=<\/license>)/;
  return (nuspec?.match(expression) ?? []).map((text) => text.trim())[0];
}

/** Names of `PackageReference` items declared with `PrivateAssets="all"` in the given project text. */
export function privatePackageReferences(projectText: string): Set<string> {
  const names = new Set<string>();
  for (const [element] of projectText.matchAll(/<PackageReference\b[^>]*>/g)) {
    const include = /\bInclude="([^"]+)"/.exec(element)?.[1];
    if (include !== undefined && /\bPrivateAssets="all"/i.test(element)) {
      names.add(include.toLowerCase());
    }
  }
  return names;
}

function closure(section: NuGetLock["dependencies"][string], roots: Iterable<string>): Set<string> {
  const byLower = new Map(
    Object.entries(section).map(([name, entry]) => [name.toLowerCase(), { name, entry }]),
  );
  const reached = new Set<string>();
  const stack = [...roots];
  for (let wanted = stack.pop(); wanted !== undefined; wanted = stack.pop()) {
    const package_ = byLower.get(wanted.toLowerCase());
    if (package_ === undefined || reached.has(package_.name)) {
      continue;
    }
    reached.add(package_.name);
    stack.push(...Object.keys(package_.entry.dependencies ?? {}));
  }
  return reached;
}

export interface NuGetProject {
  /** Directory of the project, repo-relative. */
  readonly dir: string;
  readonly lockText: string;
  /** Text of the project file and of Directory.Build.* files that apply to it. */
  readonly projectTexts: readonly string[];
}

/** NuGet packages of one project, without license (resolved separately from the cache). */
export function collectNugetProject(
  project: NuGetProject,
): { name: string; version: string; areas: Set<Area> }[] {
  const projectArea = areaOfPath(project.dir);
  const privateNames = new Set(
    project.projectTexts.flatMap((t) => [...privatePackageReferences(t)]),
  );
  const found = new Map<string, { name: string; version: string; areas: Set<Area> }>();
  const lock = JSON.parse(project.lockText) as NuGetLock;
  for (const section of Object.values(lock.dependencies)) {
    const direct = Object.entries(section).filter(([, v]) => v.type === "Direct");
    const shipped = direct
      .map(([name]) => name)
      .filter((name) => !privateNames.has(name.toLowerCase()));
    const shippedSet = closure(section, shipped);
    for (const [name, entry] of Object.entries(section)) {
      if (entry.type === "Project" || entry.resolved === undefined) {
        continue;
      }
      const key = `${name}@${entry.resolved}`;
      const record = found.get(key) ?? { name, version: entry.resolved, areas: new Set<Area>() };
      record.areas.add(shippedSet.has(name) ? projectArea : "dev-only");
      found.set(key, record);
    }
  }
  return [...found.values()];
}

export type ReadText = (path: string) => Promise<string | undefined>;

export async function readIfExists(path: string): Promise<string | undefined> {
  return readFile(path, "utf8").catch(() => undefined);
}

interface NugetRecord {
  name: string;
  version: string;
  areas: Set<Area>;
}

async function toolRecords(repoRoot: string, readText: ReadText): Promise<NugetRecord[]> {
  const manifest = await readText(join(repoRoot, ".config", "dotnet-tools.json"));
  const tools =
    manifest === undefined
      ? {}
      : (JSON.parse(manifest) as { tools: Record<string, { version: string }> }).tools;
  return Object.entries(tools).map(([name, tool]) => ({
    name,
    version: tool.version,
    areas: new Set<Area>(["dev-only"]),
  }));
}

/** Collects NuGet dependencies for all lock files plus the local tool manifest. */
export async function collectNuget(
  repoRoot: string,
  lockFiles: readonly string[],
  readText: ReadText = readIfExists,
  cacheDir: string = nugetCacheDir(),
): Promise<Dependency[]> {
  const records: NugetRecord[] = [];
  for (const lockFile of lockFiles) {
    const dir = posix.dirname(lockFile);
    const lockText = (await readText(join(repoRoot, lockFile))) ?? '{"dependencies":{}}';
    const projectTexts = await projectFilesFor(repoRoot, dir, readText);
    records.push(...collectNugetProject({ dir, lockText, projectTexts }));
  }
  records.push(...(await toolRecords(repoRoot, readText)));
  const result: Dependency[] = [];
  for (const record of records) {
    const id = record.name.toLowerCase();
    const nuspec = await readText(join(cacheDir, id, record.version.toLowerCase(), `${id}.nuspec`));
    result.push({
      ecosystem: "nuget",
      name: record.name,
      version: record.version,
      license: parseNuspecLicense(nuspec),
      areas: record.areas,
    });
  }
  return mergeDependencies(result);
}

/** Directories from `dir` up to the repository root ("." is the root). */
function ancestors(dir: string): string[] {
  const result = [dir];
  for (let current = dir; current !== ".";) {
    current = dirname(current);
    result.push(current);
  }
  return result;
}

/** Project files of a directory and Directory.Build.* files on the way up to the repository root. */
async function projectFilesFor(
  repoRoot: string,
  dir: string,
  readText: ReadText,
): Promise<string[]> {
  const names = await readdir(join(repoRoot, dir)).catch(() => [] as string[]);
  const paths = names
    .filter((n) => n.endsWith(".csproj") || n.endsWith(".projitems"))
    .map((n) => join(repoRoot, dir, n));
  for (const current of ancestors(dir)) {
    paths.push(
      join(repoRoot, current, "Directory.Build.props"),
      join(repoRoot, current, "Directory.Build.targets"),
    );
  }
  const texts = await Promise.all(paths.map(readText));
  return texts.filter((text): text is string => text !== undefined);
}

const sameName = (a: string, b: string): boolean =>
  a.localeCompare(b, "en", { sensitivity: "accent" }) === 0;

/** Merges entries with the same ecosystem, name (case-insensitive) and version, uniting their areas. */
export function mergeDependencies(dependencies: readonly Dependency[]): Dependency[] {
  const merged: Dependency[] = [];
  for (const dependency of dependencies) {
    const index = merged.findIndex(
      (existing) =>
        existing.ecosystem === dependency.ecosystem &&
        existing.version === dependency.version &&
        sameName(existing.name, dependency.name),
    );
    const existing = merged[index];
    if (existing === undefined) {
      merged.push(dependency);
    } else {
      merged[index] = { ...existing, areas: new Set([...existing.areas, ...dependency.areas]) };
    }
  }
  return merged.sort((a, b) => a.name.localeCompare(b.name));
}

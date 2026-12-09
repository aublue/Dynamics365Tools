// SPDX-License-Identifier: AGPL-3.0-only
import { readFile } from "node:fs/promises";
import { join, posix } from "node:path";

const MIT_ROOTS = ["src/runtime/ts/", "src/testing/ts/", "templates/"];
const SOURCE_EXTENSIONS = [".ts", ".tsx", ".js", ".mjs"];
const DEPENDENCY_FIELDS = [
  "dependencies",
  "devDependencies",
  "peerDependencies",
  "optionalDependencies",
];

interface PackageJson {
  name?: string;
  license?: string;
  [field: string]: unknown;
}

export function isMitTsPath(path: string): boolean {
  return MIT_ROOTS.some((root) => path.startsWith(root));
}

/** Module specifiers of static imports, re-exports, dynamic imports and require calls. */
export function importSpecifiers(source: string): string[] {
  const pattern = /(?:\bfrom\s*|\bimport\s*\(?\s*|\brequire\s*\(\s*)["']([^"']+)["']/g;
  return [...source.matchAll(pattern)].flatMap((match) =>
    match[1] === undefined ? [] : [match[1]],
  );
}

function packageOf(specifier: string): string {
  const parts = specifier.split("/");
  return specifier.startsWith("@") ? parts.slice(0, 2).join("/") : (parts[0] ?? specifier);
}

async function readPackage(root: string, file: string): Promise<PackageJson> {
  return JSON.parse(await readFile(join(root, file), "utf8")) as PackageJson;
}

/** Names and directories of the AGPL packages: every package.json outside the MIT roots declaring AGPL. */
async function agplPackages(
  root: string,
  manifests: readonly string[],
): Promise<{ names: Set<string>; dirs: string[] }> {
  const names = new Set<string>();
  const dirs: string[] = [];
  for (const manifest of manifests.filter((m) => !isMitTsPath(m))) {
    const pkg = await readPackage(root, manifest);
    if (pkg.license?.startsWith("AGPL") === true) {
      dirs.push(`${posix.dirname(manifest)}/`);
      if (pkg.name !== undefined) {
        names.add(pkg.name);
      }
    }
  }
  return { names, dirs };
}

function checkSpecifier(
  file: string,
  specifier: string,
  agpl: { names: Set<string>; dirs: string[] },
): string | undefined {
  if (specifier.startsWith(".")) {
    const target = `${posix.normalize(posix.join(posix.dirname(file), specifier))}/`;
    const hit = agpl.dirs.some((dir) => target.startsWith(dir));
    return hit ? `${file}: imports AGPL code via relative path "${specifier}"` : undefined;
  }
  return agpl.names.has(packageOf(specifier))
    ? `${file}: imports AGPL package "${packageOf(specifier)}"`
    : undefined;
}

interface AgplPackages {
  names: Set<string>;
  dirs: string[];
}

async function manifestFindings(
  root: string,
  manifest: string,
  agpl: AgplPackages,
): Promise<string[]> {
  const pkg = await readPackage(root, manifest);
  return DEPENDENCY_FIELDS.flatMap((field) =>
    Object.keys((pkg[field] as Record<string, string> | undefined) ?? {})
      .filter((name) => agpl.names.has(name))
      .map((name) => `${manifest}: ${field} lists AGPL package "${name}"`),
  );
}

async function sourceFindings(root: string, file: string, agpl: AgplPackages): Promise<string[]> {
  const text = await readFile(join(root, file), "utf8");
  return importSpecifiers(text)
    .map((specifier) => checkSpecifier(file, specifier, agpl))
    .filter((finding): finding is string => finding !== undefined);
}

/**
 * MIT TypeScript packages (src/runtime/ts, src/testing/ts, templates) must not depend on or import
 * AGPL packages. `files` are repo-relative tracked paths.
 */
export async function checkTsBoundary(root: string, files: readonly string[]): Promise<string[]> {
  const manifests = files.filter((f) => f.endsWith("package.json") && !f.includes("node_modules/"));
  const agpl = await agplPackages(root, manifests);
  const findings: string[] = [];
  for (const manifest of manifests.filter(isMitTsPath)) {
    findings.push(...(await manifestFindings(root, manifest, agpl)));
  }
  const sources = files.filter(
    (f) => isMitTsPath(f) && SOURCE_EXTENSIONS.some((extension) => f.endsWith(extension)),
  );
  for (const file of sources) {
    findings.push(...(await sourceFindings(root, file, agpl)));
  }
  return findings;
}

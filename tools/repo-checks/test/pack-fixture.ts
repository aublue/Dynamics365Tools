// SPDX-License-Identifier: AGPL-3.0-only
import { execFileSync } from "node:child_process";
import { mkdir, mkdtemp, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";

/** Files of a small repository with the layout that the pack steps expect. */
export const FIXTURE_FILES: Readonly<Record<string, string>> = {
  "Directory.Build.props":
    "<Project><PropertyGroup><VersionPrefix>1.2.3</VersionPrefix></PropertyGroup></Project>\n",
  "Directory.Packages.props":
    '<Project><ItemGroup><PackageVersion Include="Jint" Version="4.0.0" /></ItemGroup></Project>\n',
  "package.json": JSON.stringify({ name: "root", devDependencies: { vitest: "5.1.2" } }),
  "tsconfig.base.json": '{ "compilerOptions": {} }\n',
  "global.json": '{ "sdk": {} }\n',
  "nuget.config": "<configuration />\n",
  ".editorconfig": "root = true\n",
  ".gitignore": "ignored.txt\nartifacts/\n",
  "Dynamics365Tools.slnx":
    '<Solution>\n  <Project Path="src/a/A.csproj" />\n  <Project Path="src/b/B.csproj" />\n</Solution>\n',
  "src/a/A.csproj":
    "<Project><PropertyGroup><IsPackable>true</IsPackable></PropertyGroup></Project>\n",
  "src/b/B.csproj":
    "<Project><PropertyGroup><IsPackable>false</IsPackable></PropertyGroup></Project>\n",
  "src/runtime/LICENSE": "runtime license\n",
  "src/testing/LICENSE": "testing license\n",
  "src/runtime/ts/notes.txt": "not a package\n",
  "src/runtime/ts/pkg/package.json": JSON.stringify({
    name: "@d365tools/pkg",
    version: "0.0.0",
    license: "MIT",
    exports: { ".": "./src/index.ts" },
    scripts: { test: "vitest" },
    dependencies: { "@d365tools/fake": "*" },
  }),
  "src/runtime/ts/pkg/README.md": "# pkg\n",
  "src/runtime/ts/priv/package.json": JSON.stringify({ name: "@d365tools/priv", private: true }),
  "src/testing/ts/fake/package.json": JSON.stringify({
    name: "@d365tools/fake",
    license: "MIT",
    exports: { ".": "./src/index.ts" },
  }),
  "src/testing/ts/fake/README.md": "# fake\n",
  "templates/dataverse-project/frontend/package.json": JSON.stringify({
    name: "frontend",
    dependencies: { "@d365tools/pkg": "*" },
    devDependencies: { vitest: "*" },
  }),
  "templates/dataverse-project/frontend/tsconfig.json":
    '{ "extends": "../../../tsconfig.base.json" }\n',
  "templates/dataverse-project/backend/P.csproj": [
    "<Project>",
    "  <!-- @pack-replace",
    '  <PackageReference Include="D365Tools.Runtime.Plugins" />',
    "  -->",
    '  <Import Project="..\\..\\..\\src\\x.projitems" />',
    "  <!-- @pack-end -->",
    "</Project>",
    "",
  ].join("\n"),
  "templates/dataverse-project/README.md": "Paths like ../../../x are only prose here.\n",
  "templates/dataverse-project/.config/dotnet-tools.json": JSON.stringify({
    tools: { "d365tools.cli": { version: "0.1.0" } },
  }),
  "templates/dataverse-project/configdata/deletions.json":
    '{\n  "$schema": "../../../schemas/x.json",\n  "items": []\n}\n',
  "templates/dataverse-project/ignored.txt": "ignored\n",
  "templates/other/file.txt": "not part of the template\n",
  "templates/packaging/overlay/Directory.Packages.props":
    '<V>{{version}}</V><P Include="Jint" Version="{{nuget:Jint}}" />\n',
  "templates/packaging/overlay/.github/x.yml": "version: {{version}}\n",
  "templates/packaging/overlay/package.json": JSON.stringify({
    name: "project",
    workspaces: ["frontend"],
    devDependencies: { vitest: "*" },
  }),
};

/** A binary file of the template: contains a NUL byte and text that would otherwise be rewritten. */
export const BINARY_FILE = "templates/dataverse-project/backend/key.snk";
export const BINARY_CONTENT = Buffer.from([
  0,
  1,
  ...Buffer.from("../../../../x <!-- @pack-end -->"),
]);

export async function writeFiles(
  root: string,
  files: Readonly<Record<string, string>>,
): Promise<void> {
  for (const [file, content] of Object.entries(files)) {
    await mkdir(dirname(join(root, file)), { recursive: true });
    await writeFile(join(root, file), content);
  }
}

/** Creates the fixture repository in a new temporary folder (a git repository; nothing is committed). */
export async function createFixtureRepo(): Promise<string> {
  const root = await mkdtemp(join(tmpdir(), "pack-repo-"));
  await writeFiles(root, FIXTURE_FILES);
  await writeFile(join(root, BINARY_FILE), BINARY_CONTENT);
  execFileSync("git", ["init", "-q"], { cwd: root });
  execFileSync("git", ["add", "templates/dataverse-project/frontend"], { cwd: root });
  return root;
}

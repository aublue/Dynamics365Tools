// SPDX-License-Identifier: MIT
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { dirname, join } from "node:path";
import { runInNewContext } from "node:vm";
import webpack, { type Configuration, type Stats } from "webpack";

const created: string[] = [];

const TSCONFIG = JSON.stringify({
  compilerOptions: {
    target: "ES2022",
    module: "ESNext",
    moduleResolution: "bundler",
    strict: true,
    allowImportingTsExtensions: true,
    noEmit: true,
  },
});

/** Creates a temporary project with the given files (relative path to content) and a tsconfig. */
export function createProject(files: Readonly<Record<string, string>>): string {
  const root = mkdtempSync(join(tmpdir(), "webresource-build-"));
  created.push(root);
  for (const [path, content] of Object.entries({ "tsconfig.json": TSCONFIG, ...files })) {
    mkdirSync(dirname(join(root, path)), { recursive: true });
    writeFileSync(join(root, path), content);
  }
  return root;
}

/** Removes all projects created so far. */
export function removeProjects(): void {
  for (const root of created.splice(0)) {
    rmSync(root, { recursive: true, force: true });
  }
}

/** Runs webpack with the configuration. */
export function build(config: Configuration): Promise<Stats> {
  return new Promise((resolve, reject) => {
    webpack(config, (error, stats) => {
      if (error instanceof Error) {
        reject(error);
      } else if (stats === undefined) {
        reject(new Error("webpack returned no stats"));
      } else {
        resolve(stats);
      }
    });
  });
}

/** Error messages of a build. */
export function errorMessages(stats: Stats): string[] {
  return stats.compilation.errors.map((error) => error.message);
}

export function read(root: string, ...path: string[]): string {
  return readFileSync(join(root, ...path), "utf8");
}

/** Runs a built web resource like the browser does and returns the global object it created. */
export function load(code: string): Record<string, unknown> {
  const sandbox: Record<string, unknown> = {};
  runInNewContext(code, sandbox);
  return sandbox;
}

export const ENTRY_SOURCE = `/*! license banner */
// a line comment
import { greet } from "./Greeting.script.ts";
export class Marker {}
export const onLoad = (context: Xrm.Events.EventContext): string => {
  const temporaryGreetingText = greet("built");
  context.getFormContext().getAttribute("name")?.setValue(temporaryGreetingText);
  return new Marker().constructor.name;
};
`;

/** Uses syntax that a type stripper cannot handle (enum, parameter property), so the loader is needed. */
export const SCRIPT_SOURCE = `
export enum Mood { Friendly = "hello" }
export class Greeter {
  constructor(private readonly mood: Mood) {}
  greet(text: string): string { return this.mood + " " + text; }
}
export const greet = (text: string): string => new Greeter(Mood.Friendly).greet(text);
`;

/** A project with one account form. */
export function accountProject(extra: Readonly<Record<string, string>> = {}): string {
  return createProject({
    "forms/account/AccountMainForm.entry.ts": ENTRY_SOURCE,
    "forms/account/Greeting.script.ts": SCRIPT_SOURCE,
    ...extra,
  });
}

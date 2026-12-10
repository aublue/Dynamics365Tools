// SPDX-License-Identifier: MIT
import { globSync, readFileSync } from "node:fs";
import { createRequire } from "node:module";
import { join, resolve } from "node:path";
import TerserPlugin from "terser-webpack-plugin";
import webpack, { type Configuration, type EntryObject } from "webpack";

/** Name of the manifest file of a PCF control. */
export const PCF_MANIFEST = "ControlManifest.Input.xml";
/** Entry point of a control, next to its manifest. */
export const PCF_ENTRY = "index.ts";

export interface PcfConfigOptions {
  /** Project root: contains one folder per control, `tsconfig.json` and the webpack configuration. */
  readonly root: string;
  /** Folder (relative to `root`) that receives `<Control>/bundle.js`. Default `dist`. */
  readonly outputFolder?: string;
  /** `production` minifies; `development` adds source maps. */
  readonly mode: "development" | "production";
}

/** What the build needs to know about one control. */
export interface PcfControl {
  /** Folder name of the control below the project root. */
  readonly folder: string;
  readonly namespace: string;
  readonly constructor: string;
  /** Registered name, `<namespace>.<constructor>`. */
  readonly name: string;
  /** Name of the global variable that holds the bundle's exports. */
  readonly library: string;
}

const require = createRequire(import.meta.url);

/** Value of an attribute of the `<control>` start tag, or undefined. */
function attribute(manifest: string, name: string): string | undefined {
  return new RegExp(`<control\\b[^>]*?\\s${name}="([^"]*)"`).exec(manifest)?.[1];
}

/** Reads namespace and constructor from the `<control>` element of a manifest. */
export function describeControl(folder: string, manifest: string): PcfControl {
  const namespace = attribute(manifest, "namespace");
  const ctor = attribute(manifest, "constructor");
  if (namespace === undefined || ctor === undefined || namespace === "" || ctor === "") {
    throw new Error(`${folder}/${PCF_MANIFEST} has no <control> with namespace and constructor.`);
  }
  return {
    folder,
    namespace,
    constructor: ctor,
    name: `${namespace}.${ctor}`,
    library: `pcf_tools_${namespace}_${ctor}`.replaceAll(/\W/g, "_"),
  };
}

/** Finds the controls below `root`, sorted by folder name. */
export function discoverControls(root: string): PcfControl[] {
  return (
    globSync(`*/${PCF_MANIFEST}`, { cwd: root })
      // The pattern has one folder level, so the folder is the path without the manifest name.
      .map((file) => file.slice(0, -(PCF_MANIFEST.length + 1)))
      .sort((a, b) => a.localeCompare(b, "en"))
      .map((folder) =>
        describeControl(folder, readFileSync(join(root, folder, PCF_MANIFEST)).toString()),
      )
  );
}

/**
 * The code appended to a bundle: it hands the control class to the platform. When the platform exposes
 * `ComponentFramework.registerControl` the class is registered under `<namespace>.<constructor>`;
 * otherwise it is stored at that path on the global object (namespace objects are created as needed).
 */
export function registrationSnippet(control: PcfControl): string {
  const target = `${control.library}.${control.constructor}`;
  const name = JSON.stringify(control.name);
  const path = JSON.stringify(control.namespace.split("."));
  const ctor = JSON.stringify(control.constructor);
  return (
    `\n;(function(g){var c=g.ComponentFramework;if(c&&c.registerControl){c.registerControl(${name},${target});}` +
    `else{var o=g;for(var p of ${path}){o[p]=o[p]||{};o=o[p];}o[${ctor}]=${target};}})(globalThis);`
  );
}

/**
 * Creates the webpack configuration of a project's PCF controls. Every folder with a
 * `ControlManifest.Input.xml` becomes `<outputFolder>/<Folder>/bundle.js`: one self-contained,
 * unhashed file that exposes the control class and registers it as `<namespace>.<constructor>`.
 */
export function createPcfConfig(options: PcfConfigOptions): Configuration {
  const controls = discoverControls(options.root);
  const production = options.mode === "production";
  const entry: EntryObject = Object.fromEntries(
    controls.map((control) => [
      `${control.folder}/bundle`,
      {
        import: join(options.root, control.folder, PCF_ENTRY),
        library: { name: control.library, type: "var" as const },
      },
    ]),
  );
  return {
    name: "pcf",
    context: options.root,
    mode: options.mode,
    target: ["web", "es2022"],
    entry,
    output: {
      path: resolve(options.root, options.outputFolder ?? "dist"),
      filename: "[name].js",
      globalObject: "globalThis",
      clean: true,
    },
    module: {
      parser: { javascript: { dynamicImportMode: "eager" } },
      rules: [
        {
          test: /\.ts$/,
          loader: require.resolve("ts-loader"),
          // Types are checked separately with `tsc`.
          options: { transpileOnly: true, configFile: join(options.root, "tsconfig.json") },
        },
      ],
    },
    optimization: {
      splitChunks: false,
      runtimeChunk: false,
      moduleIds: "deterministic",
      chunkIds: "deterministic",
      minimize: production,
      minimizer: [
        new TerserPlugin({
          extractComments: false,
          terserOptions: { keep_classnames: true, format: { comments: false } },
        }),
      ],
    },
    devtool: production ? false : "source-map",
    performance: false,
    plugins: controls.map(
      (control) =>
        new webpack.BannerPlugin({
          raw: true,
          footer: true,
          include: `${control.folder}/bundle.js`,
          banner: registrationSnippet(control),
        }),
    ),
  };
}

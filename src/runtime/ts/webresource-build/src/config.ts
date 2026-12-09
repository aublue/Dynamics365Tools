// SPDX-License-Identifier: MIT
import { createRequire } from "node:module";
import { join, resolve } from "node:path";
import TerserPlugin from "terser-webpack-plugin";
import type { Configuration, EntryObject } from "webpack";
import { DEFAULT_ENTRIES_GLOB, discoverForms } from "./discovery.ts";
import type { FormDescriptor } from "./naming.ts";
import { BudgetPlugin, RegistrationSummaryPlugin, SUMMARY_FILE } from "./plugins.ts";

/** Default size budget of one minified web resource: 40 KB. */
export const DEFAULT_BUDGET_BYTES = 40 * 1024;

export interface WebResourceConfigOptions {
  /** Project root: contains the entry points, `tsconfig.json` and the webpack configuration. */
  readonly root: string;
  /** Publisher prefix of the solution, for example `acme`. Starts every web resource name. */
  readonly publisherPrefix: string;
  /** Folder (relative to `root`) that receives the web resources and the registration summary. */
  readonly solutionFolder: string;
  /** Glob (relative to `root`) that finds the entry points. Default `forms/**\/*.entry.ts`. */
  readonly entriesGlob?: string;
  /** `production` minifies and enforces the size budget; `development` adds source maps. */
  readonly mode: "development" | "production";
  /** Largest allowed size in bytes of one web resource in production. Default 40 KB. */
  readonly budgetBytes?: number;
}

const require = createRequire(import.meta.url);

function entryOf(root: string, form: FormDescriptor): EntryObject[string] {
  return {
    import: join(root, form.entryFile),
    library: { name: [...form.namespace], type: "assign-properties" },
  };
}

interface ModeSettings {
  readonly devtool: false | "source-map";
  readonly optimization: NonNullable<Configuration["optimization"]>;
  readonly plugins: NonNullable<Configuration["plugins"]>;
}

function modeSettings(
  options: WebResourceConfigOptions,
  forms: ReadonlyMap<string, FormDescriptor>,
): ModeSettings {
  if (options.mode !== "production") {
    return { devtool: "source-map", optimization: { minimize: false }, plugins: [] };
  }
  return {
    devtool: false,
    optimization: {
      minimize: true,
      // Class names are kept as a safety net for code that relies on `constructor.name`.
      minimizer: [
        new TerserPlugin({
          extractComments: false,
          terserOptions: { keep_classnames: true, format: { comments: false } },
        }),
      ],
    },
    plugins: [new BudgetPlugin(forms, options.budgetBytes ?? DEFAULT_BUDGET_BYTES)],
  };
}

/**
 * Creates the webpack configuration of a Dataverse project's form web resources.
 *
 * Every `*.entry.ts` file found by `entriesGlob` becomes one self-contained file
 * `<prefix>_/forms/<entity>/<FormName>.js` below `solutionFolder`, which exposes the entry's
 * exports (`onLoad`) as the global `<prefix>.forms.<entity>.<FormName>`. The build produces
 * no chunks and no hashes, so equal sources give identical output.
 */
export function createWebResourceConfig(options: WebResourceConfigOptions): Configuration {
  const forms = discoverForms(
    options.root,
    options.publisherPrefix,
    options.entriesGlob ?? DEFAULT_ENTRIES_GLOB,
  );
  const byEntry = new Map(forms.map((form) => [form.entryName, form]));
  const specific = modeSettings(options, byEntry);
  const prefixFolder = `${options.publisherPrefix}_/`;
  return {
    name: options.publisherPrefix,
    context: options.root,
    mode: options.mode,
    target: ["web", "es2022"],
    entry: Object.fromEntries(forms.map((form) => [form.entryName, entryOf(options.root, form)])),
    output: {
      path: resolve(options.root, options.solutionFolder),
      filename: "[name].js",
      globalObject: "globalThis",
      // Only the files this build owns are cleaned; other web resources in the folder stay.
      clean: {
        keep: (asset) => asset !== SUMMARY_FILE && !asset.startsWith(prefixFolder),
      },
    },
    resolve: { extensions: [".ts", ".js"] },
    module: {
      // Dynamic import() is bundled into the file; a web resource never loads chunks at run time.
      parser: { javascript: { dynamicImportMode: "eager" } },
      rules: [
        {
          test: /\.ts$/,
          exclude: /node_modules/,
          loader: require.resolve("ts-loader"),
          // Types are checked separately with `tsc`.
          options: {
            transpileOnly: true,
            configFile: join(options.root, "tsconfig.json"),
            compilerOptions: { noEmit: false, allowImportingTsExtensions: false },
          },
        },
      ],
    },
    optimization: {
      splitChunks: false,
      runtimeChunk: false,
      moduleIds: "deterministic",
      chunkIds: "deterministic",
      ...specific.optimization,
    },
    devtool: specific.devtool,
    performance: false,
    plugins: [...specific.plugins, new RegistrationSummaryPlugin(byEntry, options.root)],
  };
}

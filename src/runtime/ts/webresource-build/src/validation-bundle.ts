// SPDX-License-Identifier: MIT
import { createRequire } from "node:module";
import { join, resolve } from "node:path";
import TerserPlugin from "terser-webpack-plugin";
import type { Compiler, Configuration } from "webpack";

/** Default file name of the rules bundle. */
export const VALIDATION_BUNDLE_FILE = "validation-rules.js";

/** Default global the bundle assigns its exports to. */
export const VALIDATION_GLOBAL = "d365Validation";

/** Default size budget of the rules bundle in production: 16 KB. */
export const DEFAULT_VALIDATION_BUDGET_BYTES = 16 * 1024;

/** Language level of the bundle. Jint supports it fully; nothing newer reaches the plug-in. */
export const VALIDATION_BUNDLE_TARGET = "es2017";

export interface ValidationBundleOptions {
  /** Project root: contains the entry and `tsconfig.json`. */
  readonly root: string;
  /** Entry file relative to `root`, for example `validation/validation.rules.entry.ts`. */
  readonly entry: string;
  /** Folder (relative to `root`) that receives the bundle. */
  readonly outputFolder: string;
  /** File name of the bundle. Default {@link VALIDATION_BUNDLE_FILE}. */
  readonly fileName?: string;
  /** Global that receives the entry's exports. Default {@link VALIDATION_GLOBAL}. */
  readonly globalName?: string;
  /** `production` minifies and enforces the size budget; `development` keeps the code readable. */
  readonly mode: "development" | "production";
  /** Largest allowed size in bytes in production. Default {@link DEFAULT_VALIDATION_BUDGET_BYTES}. */
  readonly budgetBytes?: number;
  /** First line of the bundle, for example an SPDX license comment. Written after minification. */
  readonly banner?: string;
}

const require = createRequire(import.meta.url);

/** Message of the build error for a bundle over budget. */
export function validationBudgetMessage(
  file: string,
  sizeBytes: number,
  budgetBytes: number,
): string {
  return `Validation bundle ${file} is ${String(sizeBytes)} bytes, over the budget of ${String(budgetBytes)} bytes.`;
}

/** Fails the build when the bundle is larger than the budget. */
export class ValidationBudgetPlugin {
  private readonly file: string;
  private readonly budgetBytes: number;

  constructor(file: string, budgetBytes: number) {
    this.file = file;
    this.budgetBytes = budgetBytes;
  }

  apply(compiler: Compiler): void {
    const name = "ValidationBudgetPlugin";
    compiler.hooks.thisCompilation.tap(name, (compilation) => {
      compilation.hooks.processAssets.tap(
        { name, stage: compiler.webpack.Compilation.PROCESS_ASSETS_STAGE_REPORT },
        () => {
          const size = compilation.getAsset(this.file)?.source.size() ?? 0;
          if (size > this.budgetBytes) {
            const message = validationBudgetMessage(this.file, size, this.budgetBytes);
            compilation.errors.push(new compiler.webpack.WebpackError(message));
          }
        },
      );
    });
  }
}

/** Writes `banner` as the first line of the bundle, after minification. */
export class ValidationBannerPlugin {
  private readonly file: string;
  private readonly banner: string;

  constructor(file: string, banner: string) {
    this.file = file;
    this.banner = banner;
  }

  apply(compiler: Compiler): void {
    const name = "ValidationBannerPlugin";
    const { ConcatSource } = compiler.webpack.sources;
    compiler.hooks.thisCompilation.tap(name, (compilation) => {
      compilation.hooks.processAssets.tap(
        { name, stage: compiler.webpack.Compilation.PROCESS_ASSETS_STAGE_DEV_TOOLING },
        () => {
          compilation.updateAsset(
            this.file,
            (source) => new ConcatSource(`// ${this.banner}\n`, source),
          );
        },
      );
    });
  }
}

function plugins(
  options: ValidationBundleOptions,
  file: string,
): NonNullable<Configuration["plugins"]> {
  const budget =
    options.mode === "production"
      ? [new ValidationBudgetPlugin(file, options.budgetBytes ?? DEFAULT_VALIDATION_BUDGET_BYTES)]
      : [];
  const banner =
    options.banner === undefined ? [] : [new ValidationBannerPlugin(file, options.banner)];
  return [...budget, ...banner];
}

/**
 * Creates the webpack configuration of a rules bundle: one self-contained ES2017 script without
 * module loader, chunks, DOM access or source maps that assigns the exports of `entry` to the
 * global `globalName`. Plug-ins run it through Jint and call `d365Validation.validate(table, json)`.
 * Equal sources give identical output.
 */
export function createValidationBundleConfig(options: ValidationBundleOptions): Configuration {
  const file = options.fileName ?? VALIDATION_BUNDLE_FILE;
  const production = options.mode === "production";
  return {
    name: "validation-rules",
    context: options.root,
    mode: options.mode,
    target: VALIDATION_BUNDLE_TARGET,
    entry: {
      rules: {
        import: join(options.root, options.entry),
        filename: file,
        library: { name: options.globalName ?? VALIDATION_GLOBAL, type: "assign-properties" },
      },
    },
    output: {
      path: resolve(options.root, options.outputFolder),
      globalObject: "globalThis",
      iife: true,
      // One chunk and no platform: nothing is ever loaded at run time.
      chunkFormat: "array-push",
      chunkLoading: false,
      wasmLoading: false,
      workerChunkLoading: false,
    },
    module: {
      rules: [
        {
          // JavaScript too: published @d365tools packages ship ES2022 JavaScript that must be lowered as well.
          test: /\.[jt]s$/,
          loader: require.resolve("ts-loader"),
          options: {
            transpileOnly: true,
            configFile: join(options.root, "tsconfig.json"),
            compilerOptions: { target: VALIDATION_BUNDLE_TARGET },
          },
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
          terserOptions: { ecma: 2017, format: { comments: false } },
        }),
      ],
    },
    devtool: false,
    performance: false,
    plugins: plugins(options, file),
  };
}

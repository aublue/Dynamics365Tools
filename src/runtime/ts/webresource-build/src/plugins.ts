// SPDX-License-Identifier: MIT
import type { Compilation, Compiler } from "webpack";
import { collectFormAssets, scriptFiles, type FormAsset } from "./form-assets.ts";
import type { FormDescriptor } from "./naming.ts";

/** Name of the file that lists the web resources to register. */
export const SUMMARY_FILE = "registration-summary.json";

/** One form in the registration summary. */
export interface SummaryEntry {
  readonly webResourceName: string;
  /** Function name for the form editor ("pass execution context as first parameter" enabled). */
  readonly functionName: string;
  /** Project-relative paths of the form scripts bundled into the web resource. */
  readonly scripts: readonly string[];
  readonly sizeBytes: number;
}

/** Content of {@link SUMMARY_FILE}, sorted by web resource name. */
export interface RegistrationSummary {
  readonly version: 1;
  readonly forms: readonly SummaryEntry[];
}

/** Builds the summary of the given built forms. */
export function buildSummary(assets: readonly FormAsset[], root: string): RegistrationSummary {
  return {
    version: 1,
    forms: assets.map(({ form, sizeBytes, resources }) => ({
      webResourceName: form.webResourceName,
      functionName: form.functionName,
      scripts: scriptFiles(resources, root),
      sizeBytes,
    })),
  };
}

/** Message of the build error for a web resource over budget. */
export function budgetMessage(asset: FormAsset, budgetBytes: number): string {
  return `Web resource ${asset.form.webResourceName} is ${String(asset.sizeBytes)} bytes, over the budget of ${String(budgetBytes)} bytes.`;
}

function tapReport(
  compiler: Compiler,
  name: string,
  forms: ReadonlyMap<string, FormDescriptor>,
  report: (assets: FormAsset[], compilation: Compilation) => void,
): void {
  compiler.hooks.thisCompilation.tap(name, (compilation) => {
    compilation.hooks.processAssets.tap(
      { name, stage: compiler.webpack.Compilation.PROCESS_ASSETS_STAGE_REPORT },
      () => {
        report(collectFormAssets(compilation, forms), compilation);
      },
    );
  });
}

/** Fails the build when a form's web resource is larger than the budget. */
export class BudgetPlugin {
  private readonly forms: ReadonlyMap<string, FormDescriptor>;
  private readonly budgetBytes: number;

  constructor(forms: ReadonlyMap<string, FormDescriptor>, budgetBytes: number) {
    this.forms = forms;
    this.budgetBytes = budgetBytes;
  }

  apply(compiler: Compiler): void {
    tapReport(compiler, "BudgetPlugin", this.forms, (assets, compilation) => {
      for (const asset of assets.filter((candidate) => candidate.sizeBytes > this.budgetBytes)) {
        compilation.errors.push(
          new compiler.webpack.WebpackError(budgetMessage(asset, this.budgetBytes)),
        );
      }
    });
  }
}

/** Emits {@link SUMMARY_FILE} next to the web resources. */
export class RegistrationSummaryPlugin {
  private readonly forms: ReadonlyMap<string, FormDescriptor>;
  private readonly root: string;

  constructor(forms: ReadonlyMap<string, FormDescriptor>, root: string) {
    this.forms = forms;
    this.root = root;
  }

  apply(compiler: Compiler): void {
    tapReport(compiler, "RegistrationSummaryPlugin", this.forms, (assets, compilation) => {
      const text = `${JSON.stringify(buildSummary(assets, this.root), null, 2)}\n`;
      compilation.emitAsset(SUMMARY_FILE, new compiler.webpack.sources.RawSource(text));
    });
  }
}

// SPDX-License-Identifier: MIT
import { DiError, topologicalOrder, type Class, type Dep } from "@d365tools/di";
import { NullLogger } from "@d365tools/logging";
import type { FormEntryConfig } from "./form-entry.ts";
import type { FormTypeBase } from "./form-types.ts";
import {
  bindValue,
  createRuntimeContainer,
  platformGlobalContext,
  registerSelf,
  serviceClasses,
} from "./services.ts";
import { Tokens } from "./tokens.ts";

function describe(dep: Dep): string {
  return typeof dep === "symbol" ? String(dep.description) : dep.name;
}

/**
 * Checks a form entry configuration without a form: the scripts must be free of dependency cycles
 * and every dependency of a script or service class must be registered. Nothing is instantiated.
 * Meant for a unit test per form entry, so mistakes fail the build instead of the form.
 * @throws DiError with key `di.cycle` or `di.missingRegistration`
 */
export function verifyFormEntry<TForm extends FormTypeBase>(config: FormEntryConfig<TForm>): void {
  const scripts = topologicalOrder(config.scripts);
  const container = createRuntimeContainer(config, new NullLogger(), platformGlobalContext, [
    bindValue(Tokens.FormContext, undefined as never),
    bindValue(Tokens.ExecutionContext, undefined as never),
  ]);
  for (const script of scripts) {
    registerSelf(container, script);
  }
  const classes =
    config.services === undefined ? scripts : [...scripts, ...serviceClasses(config.services)];
  for (const cls of classes) {
    for (const dep of (cls as Class<unknown> & { inject?: readonly Dep[] }).inject ?? []) {
      if (!container.has(dep)) {
        const token = describe(dep);
        throw new DiError(
          "di.missingRegistration",
          { token, path: [cls.name] },
          `No registration for ${token} (required by: ${cls.name})`,
        );
      }
    }
  }
}

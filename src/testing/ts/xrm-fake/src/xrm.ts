// SPDX-License-Identifier: MIT
import { partialFake } from "./errors.ts";
import type { FakeFormContext } from "./form-context.ts";
import { createGlobalContext } from "./global-context.ts";
import { FakeNavigation, createUtility, type FakeUtility } from "./navigation.ts";
import type { GlobalContextSpec } from "./spec.ts";
import { FakeWebApi } from "./web-api.ts";

/** Options for {@link createXrm}. */
export interface XrmFakeOptions extends GlobalContextSpec {
  /** Form whose global context `Xrm.Utility.getGlobalContext()` returns. */
  readonly formContext?: FakeFormContext;
}

/**
 * The fake `Xrm` namespace object. Calling members of the deprecated `Xrm.Page`/`Xrm.Mobile` or of the
 * device, encoding, panel and app APIs throws.
 */
export interface FakeXrm extends Xrm.XrmStatic {
  readonly WebApi: FakeWebApi;
  readonly Navigation: FakeNavigation;
  readonly Utility: FakeUtility;
}

/** Creates a fake `Xrm` namespace object. */
export function createXrm(options: XrmFakeOptions = {}): FakeXrm {
  const globalContext = options.formContext?.globalContext ?? createGlobalContext(options);
  // The deprecated Xrm.Page and Xrm.Mobile are left out on purpose: using them throws.
  return partialFake<FakeXrm>("Xrm", {
    WebApi: new FakeWebApi(),
    Navigation: new FakeNavigation(),
    Utility: createUtility(globalContext),
    Panel: partialFake<Xrm.Panel>("Xrm.Panel", {}),
    Device: partialFake<Xrm.Device>("Xrm.Device", {}),
    Encoding: partialFake<Xrm.Encoding>("Xrm.Encoding", {}),
    App: partialFake<Xrm.App>("Xrm.App", {}),
  });
}

/** Handle returned by {@link installXrm}. */
export interface XrmInstallation {
  readonly xrm: FakeXrm;
  /** Restores whatever `Xrm` the target had before (or removes it). */
  readonly uninstall: () => void;
}

/** Publishes a fake as the global `Xrm` for code that reads it directly. */
export function installXrm(
  target: object = globalThis,
  xrm: FakeXrm = createXrm(),
): XrmInstallation {
  const previous = Object.getOwnPropertyDescriptor(target, "Xrm");
  Object.defineProperty(target, "Xrm", { value: xrm, configurable: true, writable: true });
  return {
    xrm,
    uninstall: () => {
      if (previous === undefined) {
        Reflect.deleteProperty(target, "Xrm");
      } else {
        Object.defineProperty(target, "Xrm", previous);
      }
    },
  };
}

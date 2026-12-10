// SPDX-License-Identifier: MIT
import type { Container } from "@d365tools/di";
import { Tokens } from "@d365tools/form-runtime";
import { WebApiClient } from "./client.ts";
import { RequestCounter } from "./observer.ts";
import { WebApiTokens } from "./tokens.ts";

/**
 * Registers the client. Anything already registered (a PCF transport, a custom observer) is kept. The
 * default transport is the platform `Xrm.WebApi` from the form-runtime token.
 */
export function registerWebApi(container: Container): Container {
  if (!container.has(WebApiTokens.Transport)) {
    container.useFactory(WebApiTokens.Transport, (r) => r.resolve(Tokens.WebApi));
  }
  if (!container.has(WebApiTokens.RequestObserver)) {
    container.useFactory(WebApiTokens.RequestObserver, () => new RequestCounter());
  }
  return container.useClass(WebApiTokens.Client, WebApiClient);
}

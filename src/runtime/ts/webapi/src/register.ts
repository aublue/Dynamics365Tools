// SPDX-License-Identifier: MIT
import type { Container } from "@d365tools/di";
import { WebApiClient } from "./client.ts";
import { RequestCounter } from "./observer.ts";
import { WebApiTokens } from "./tokens.ts";
import { createXrmTransport } from "./xrm-transport.ts";

/**
 * Registers the client. Anything already registered (a PCF transport, a custom observer) is kept. The
 * default transport is the global `Xrm.WebApi`, read on every call.
 */
export function registerWebApi(container: Container): Container {
  if (!container.has(WebApiTokens.Transport)) {
    container.useFactory(WebApiTokens.Transport, createXrmTransport);
  }
  if (!container.has(WebApiTokens.RequestObserver)) {
    container.useFactory(WebApiTokens.RequestObserver, () => new RequestCounter());
  }
  return container.useClass(WebApiTokens.Client, WebApiClient);
}

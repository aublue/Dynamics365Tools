// SPDX-License-Identifier: MIT
import { createToken } from "@d365tools/di";
import type { IWebApiClient } from "./client.ts";
import type { IWebApiRequestObserver } from "./observer.ts";
import type { IWebApiTransport } from "./transport.ts";

/** Dependency tokens of the Web API client. */
export const WebApiTokens = {
  /** The platform transport: `Xrm.WebApi` in form scripts, `context.webAPI` in PCF. */
  Transport: createToken<IWebApiTransport>("WebApiTransport"),
  /** Diagnostics hook told about every request; defaults to a `RequestCounter`. */
  RequestObserver: createToken<IWebApiRequestObserver>("WebApiRequestObserver"),
  Client: createToken<IWebApiClient>("WebApiClient"),
} as const;

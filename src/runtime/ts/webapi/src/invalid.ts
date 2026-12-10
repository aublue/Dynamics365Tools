// SPDX-License-Identifier: MIT
import { D365Error, D365Exception } from "@d365tools/errors";
import { webapi_invalidArgument, webapi_invalidResponse } from "./messages.ts";

/** Creates the exception for a value the client cannot turn into a request. `argument` names the value. */
export function invalidArgument(argument: string): D365Exception {
  return new D365Exception(new D365Error(webapi_invalidArgument.key, { argument }));
}

/** Creates the exception for a server answer the client does not understand. */
export function invalidResponse(): D365Exception {
  return new D365Exception(new D365Error(webapi_invalidResponse.key));
}

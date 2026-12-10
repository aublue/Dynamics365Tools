// SPDX-License-Identifier: MIT
import { createToken } from "@d365tools/di";
import type { ILogger } from "./logger.ts";

/**
 * Dependency token of the logger. Form scripts (`Tokens.Logger` of form-runtime), PCF controls and the
 * Web API client all resolve this one token, so a single registration serves every runtime.
 */
export const LoggerToken = createToken<ILogger>("Logger");

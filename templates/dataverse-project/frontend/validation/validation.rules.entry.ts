// SPDX-License-Identifier: MIT
import { createJsonEntry, createValidator } from "@d365tools/validation";
import { accountRules } from "./account.rules.ts";

/**
 * Entry of the rules bundle `validation-rules.js` that the plug-ins embed and run through Jint as
 * `d365Validation.validate(table, recordJson)`. List the rule set of every validated table here.
 */
export const { validate } = createJsonEntry(createValidator([accountRules]));

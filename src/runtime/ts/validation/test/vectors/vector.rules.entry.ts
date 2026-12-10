// SPDX-License-Identifier: MIT
import { createJsonEntry, createValidator } from "../../src/index.ts";
import { vectorRules } from "./vector.rules.ts";

/** Entry of the vector rules bundle: `d365Validation.validate(table, recordJson)`. */
export const { validate } = createJsonEntry(createValidator([vectorRules]));

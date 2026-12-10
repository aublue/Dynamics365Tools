// SPDX-License-Identifier: MIT
import { createFormEntry } from "@d365tools/form-runtime";
import type { %%Form%% } from "../../generated/earlybound/index.ts";
// dvt:imports

/** Registered in the form editor as the OnLoad function of this form's web resource. */
export const onLoad = createFormEntry<%%Form%%>({
  scripts: [
    // dvt:scripts
  ],
});

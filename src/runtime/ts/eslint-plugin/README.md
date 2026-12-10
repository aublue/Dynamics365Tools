<!-- SPDX-License-Identifier: MIT -->

# @d365tools/eslint-plugin

ESLint rules for Dynamics 365 form scripts. MIT licensed. Every message names the fix.

| Rule                         | Reports                                                                                     | Fix                                  |
| ---------------------------- | ------------------------------------------------------------------------------------------- | ------------------------------------ |
| `no-string-attribute-access` | `getAttribute("name")`, `getControl("name")` with a string literal                          | Generated form types and constants   |
| `no-xrm-page`                | `Xrm.Page`                                                                                  | The `formContext` of the execution   |
| `no-sync-xhr`                | `request.open(method, url, false)`                                                          | Typed Web API client, `await`        |
| `no-parent-dom`              | `parent.document`, `top.document`, `window.parent`, `window.top`, `document.getElementById` | Client API through the `formContext` |

## Use it

```ts
import { recommended } from "@d365tools/eslint-plugin";

export default [
  // ...
  {
    files: ["src/**/*.ts"],
    ignores: ["**/test/**"],
    plugins: recommended.plugins,
    rules: recommended.rules,
  },
];
```

Locally declared variables named `parent`, `top`, `window`, `document` or `Xrm` are not reported.

// SPDX-License-Identifier: MIT
import type { Rule } from "eslint";
import type { Expression, Super } from "estree";
import { isGlobalReference, propertyName } from "../ast.ts";

/** `Xrm` as a global, or a member called `Xrm` such as `window.Xrm`. */
function isXrm(context: Rule.RuleContext, target: Expression | Super): boolean {
  if (target.type === "Identifier") {
    return target.name === "Xrm" && isGlobalReference(context, target);
  }
  return target.type === "MemberExpression" && propertyName(target) === "Xrm";
}

export const noXrmPage: Rule.RuleModule = {
  meta: {
    type: "problem",
    docs: { description: "Disallow the deprecated Xrm.Page." },
    schema: [],
    messages: {
      xrmPage:
        "Xrm.Page is deprecated. Use the formContext from the execution context, or a form-context service from the container.",
    },
  },
  create(context) {
    return {
      MemberExpression(node) {
        if (propertyName(node) === "Page" && isXrm(context, node.object)) {
          context.report({ node, messageId: "xrmPage" });
        }
      },
    };
  },
};

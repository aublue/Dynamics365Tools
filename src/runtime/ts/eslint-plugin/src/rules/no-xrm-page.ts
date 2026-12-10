// SPDX-License-Identifier: MIT
import type { Rule } from "eslint";
import { isGlobalReference, propertyName } from "../ast.ts";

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
        if (propertyName(node) !== "Page") {
          return;
        }
        const target = node.object;
        const isXrm =
          target.type === "Identifier"
            ? target.name === "Xrm" && isGlobalReference(context, target)
            : target.type === "MemberExpression" && propertyName(target) === "Xrm";
        if (isXrm) {
          context.report({ node, messageId: "xrmPage" });
        }
      },
    };
  },
};

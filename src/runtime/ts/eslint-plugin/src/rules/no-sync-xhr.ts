// SPDX-License-Identifier: MIT
import type { Rule } from "eslint";
import { calleeMember, propertyName } from "../ast.ts";

export const noSyncXhr: Rule.RuleModule = {
  meta: {
    type: "problem",
    docs: { description: "Disallow synchronous XMLHttpRequest." },
    schema: [],
    messages: {
      syncXhr:
        "Do not send synchronous requests. Use the typed Web API client and await the result.",
    },
  },
  create(context) {
    return {
      CallExpression(node) {
        const callee = calleeMember(node);
        const asyncFlag = node.arguments[2];
        if (
          callee !== undefined &&
          propertyName(callee) === "open" &&
          asyncFlag?.type === "Literal" &&
          asyncFlag.value === false
        ) {
          context.report({ node, messageId: "syncXhr" });
        }
      },
    };
  },
};

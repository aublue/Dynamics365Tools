// SPDX-License-Identifier: MIT
import type { Rule } from "eslint";
import { calleeMember, isStringLiteral, propertyName } from "../ast.ts";

const METHODS = new Set(["getAttribute", "getControl"]);

export const noStringAttributeAccess: Rule.RuleModule = {
  meta: {
    type: "problem",
    docs: { description: "Disallow addressing form attributes and controls with string literals." },
    schema: [],
    messages: {
      literal:
        "Do not pass a string literal to {{method}}. Use the generated form types and name constants instead.",
    },
  },
  create(context) {
    return {
      CallExpression(node) {
        const callee = calleeMember(node);
        if (callee === undefined) {
          return;
        }
        const method = propertyName(callee);
        // Stryker disable next-line ConditionalExpression: an unnamed member never matches the method table either.
        if (method !== undefined && METHODS.has(method) && isStringLiteral(node.arguments[0])) {
          context.report({ node, messageId: "literal", data: { method } });
        }
      },
    };
  },
};

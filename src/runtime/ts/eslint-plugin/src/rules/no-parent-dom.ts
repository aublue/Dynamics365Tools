// SPDX-License-Identifier: MIT
import type { Rule } from "eslint";
import { isGlobalReference, propertyName } from "../ast.ts";

/** Global objects and the members of them that reach into the DOM of the host page or the form. */
const FORBIDDEN: ReadonlyMap<string, ReadonlySet<string>> = new Map([
  ["parent", new Set(["document"])],
  ["top", new Set(["document"])],
  ["window", new Set(["parent", "top"])],
  ["document", new Set(["getElementById"])],
]);

export const noParentDom: Rule.RuleModule = {
  meta: {
    type: "problem",
    docs: { description: "Disallow DOM access to the parent window and to the form DOM." },
    schema: [],
    messages: {
      dom: "Do not reach into the DOM of the host page or the form ({{access}}). Use the client API through the formContext, or a component of your own.",
    },
  },
  create(context) {
    return {
      MemberExpression(node) {
        const object = node.object;
        const member = propertyName(node);
        // Stryker disable next-line ConditionalExpression,LogicalOperator,BlockStatement: an unnamed object or member never matches the lookup table either.
        if (object.type !== "Identifier" || member === undefined) {
          return;
        }
        if (
          FORBIDDEN.get(object.name)?.has(member) === true &&
          isGlobalReference(context, object)
        ) {
          context.report({ node, messageId: "dom", data: { access: `${object.name}.${member}` } });
        }
      },
    };
  },
};

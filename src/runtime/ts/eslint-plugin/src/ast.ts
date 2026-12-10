// SPDX-License-Identifier: MIT
import type { Rule, Scope } from "eslint";
import type { Expression, Identifier, MemberExpression, Node, SpreadElement } from "estree";

/** Name of the accessed property for `a.b` and `a["b"]`; undefined for any other computed access. */
export function propertyName(node: MemberExpression): string | undefined {
  const property = node.property;
  if (!node.computed && property.type === "Identifier") {
    return property.name;
  }
  if (node.computed && property.type === "Literal" && typeof property.value === "string") {
    return property.value;
  }
  return undefined;
}

/** True for `"text"` and for a template literal without placeholders. */
export function isStringLiteral(node: Expression | SpreadElement | undefined): boolean {
  if (node?.type === "Literal") {
    return typeof node.value === "string";
  }
  return node?.type === "TemplateLiteral" && node.expressions.length === 0;
}

/** True when the identifier refers to a global, that is, no scope declares a variable of that name. */
export function isGlobalReference(context: Rule.RuleContext, node: Identifier): boolean {
  let scope: Scope.Scope | null = context.sourceCode.getScope(node);
  while (scope !== null) {
    if ((scope.set.get(node.name)?.defs.length ?? 0) > 0) {
      return false;
    }
    scope = scope.upper;
  }
  return true;
}

/** The callee of a call as a member expression, if it is one. */
export function calleeMember(node: Node): MemberExpression | undefined {
  return node.type === "CallExpression" && node.callee.type === "MemberExpression"
    ? node.callee
    : undefined;
}

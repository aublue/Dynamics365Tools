// SPDX-License-Identifier: MIT
import type { Rule, Scope } from "eslint";
import type {
  CallExpression,
  Expression,
  Identifier,
  MemberExpression,
  SpreadElement,
} from "estree";

/** Name of the accessed property for `a.b` and `a["b"]`; undefined for any other access, such as `a[b]`. */
export function propertyName(node: MemberExpression): string | undefined {
  const property = node.property;
  if (property.type === "Identifier") {
    return node.computed ? undefined : property.name;
  }
  // Stryker disable next-line ConditionalExpression,LogicalOperator: only literals carry a value, so the type test is redundant at runtime and exists for the type checker.
  return property.type === "Literal" && typeof property.value === "string"
    ? property.value
    : undefined;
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
export function calleeMember(node: CallExpression): MemberExpression | undefined {
  return node.callee.type === "MemberExpression" ? node.callee : undefined;
}

// SPDX-License-Identifier: MIT
import type { FieldName, TableDescriptor } from "./descriptor.ts";
import { fieldOf, serverName } from "./descriptor.ts";
import { invalidArgument } from "./invalid.ts";
import type { FilterValue } from "./literals.ts";
import { literal, quote } from "./literals.ts";

/** A built `$filter` expression. Create it with {@link createFilters}. */
export class FilterExpression {
  constructor(readonly text: string) {}
}

type Comparison = "eq" | "ne" | "gt" | "lt" | "ge" | "le";
type StringFunction = "contains" | "startswith" | "endswith";

/** Typed `$filter` builder for one table. */
export interface Filters<Row extends object> {
  eq(field: FieldName<Row>, value: FilterValue): FilterExpression;
  ne(field: FieldName<Row>, value: FilterValue): FilterExpression;
  gt(field: FieldName<Row>, value: FilterValue): FilterExpression;
  lt(field: FieldName<Row>, value: FilterValue): FilterExpression;
  ge(field: FieldName<Row>, value: FilterValue): FilterExpression;
  le(field: FieldName<Row>, value: FilterValue): FilterExpression;
  contains(field: FieldName<Row>, value: string): FilterExpression;
  startswith(field: FieldName<Row>, value: string): FilterExpression;
  endswith(field: FieldName<Row>, value: string): FilterExpression;
  isNull(field: FieldName<Row>): FilterExpression;
  isNotNull(field: FieldName<Row>): FilterExpression;
  and(...parts: readonly FilterExpression[]): FilterExpression;
  or(...parts: readonly FilterExpression[]): FilterExpression;
  not(part: FilterExpression): FilterExpression;
}

function combine(operator: "and" | "or", parts: readonly FilterExpression[]): FilterExpression {
  const [first, ...rest] = parts;
  if (first === undefined) {
    throw invalidArgument("filter");
  }
  return rest.length === 0
    ? first
    : new FilterExpression(`(${parts.map((part) => part.text).join(` ${operator} `)})`);
}

/** Creates the filter builder for a table. Values are checked against the kind of the column. */
export function createFilters<Row extends object>(table: TableDescriptor<Row>): Filters<Row> {
  const column = (field: FieldName<Row>): string => serverName(fieldOf(table, field));
  const compare =
    (operator: Comparison) =>
    (field: FieldName<Row>, value: FilterValue): FilterExpression =>
      new FilterExpression(
        `${column(field)} ${operator} ${literal(fieldOf(table, field).kind, value)}`,
      );
  const call =
    (name: StringFunction) =>
    (field: FieldName<Row>, value: string): FilterExpression => {
      if (typeof value !== "string") {
        throw invalidArgument("value");
      }
      return new FilterExpression(`${name}(${column(field)},${quote(value)})`);
    };
  return {
    eq: compare("eq"),
    ne: compare("ne"),
    gt: compare("gt"),
    lt: compare("lt"),
    ge: compare("ge"),
    le: compare("le"),
    contains: call("contains"),
    startswith: call("startswith"),
    endswith: call("endswith"),
    isNull: (field) => new FilterExpression(`${column(field)} eq null`),
    isNotNull: (field) => new FilterExpression(`${column(field)} ne null`),
    and: (...parts) => combine("and", parts),
    or: (...parts) => combine("or", parts),
    not: (part) => new FilterExpression(`not (${part.text})`),
  };
}

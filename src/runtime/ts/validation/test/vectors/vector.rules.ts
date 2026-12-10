// SPDX-License-Identifier: MIT
import {
  crossField,
  defineTable,
  maxLength,
  pattern,
  range,
  required,
  ruleSet,
  when,
} from "../../src/index.ts";
import { vector_amountTooHigh, vector_codeTooLong, vector_dueTooEarly } from "./vector.texts.ts";

/** A table with one column of every kind, used by the shared test vectors. */
export const VectorTable = defineTable("acme_vector", {
  title: "string",
  code: "string",
  email: "string",
  amount: "number",
  quantity: "number",
  discount: "number",
  active: "boolean",
  kind: "choice",
  tags: "choices",
  ownerid: "lookup",
  due: "dateTime",
});

/** Every combinator and every regular expression feature the vectors check on both engines. */
export const vectorRules = ruleSet(VectorTable, [
  required("title"),
  maxLength("title", 10),
  maxLength("code", 6, { message: vector_codeTooLong }),
  pattern("code", /^[A-Z]{2}-[0-9]{3}$/),
  pattern("email", /^[^@\s]+@[^@\s]+\.[a-z]{2,}$/i),
  pattern("title", /^\w[\w ]*$/m),
  range("amount", { min: 0, max: 100.5 }),
  range("quantity", { min: 1 }),
  range("discount", { max: 50 }),
  when((record) => record.active === true, required("ownerid"), required("quantity")),
  when((record) => record.kind === 2, required("tags")),
  crossField({
    fields: ["amount", "quantity"],
    test: (record) => (record.amount ?? 0) <= (record.quantity ?? 0) * 10,
    message: vector_amountTooHigh,
    args: (record) => ({ limit: (record.quantity ?? 0) * 10 }),
  }),
  crossField({
    fields: ["due"],
    test: (record) => record.due === undefined || record.due === null || record.due >= "2020",
    message: vector_dueTooEarly,
  }),
]);

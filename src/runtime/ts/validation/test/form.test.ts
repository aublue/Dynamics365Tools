// SPDX-License-Identifier: MIT
import { createFormEntry, type FormTypeBase } from "@d365tools/form-runtime";
import { BufferingLogger } from "@d365tools/logging";
import {
  createFormContext,
  type FakeAttribute,
  type FakeControl,
  type FakeFormContext,
  type FormSpec,
} from "@d365tools/xrm-fake";
import { describe, expect, it } from "vitest";
import {
  crossField,
  defineTable,
  maxLength,
  required,
  ruleSet,
  type ValidationFailure,
} from "../src/index.ts";
import {
  VALIDATION_NOTIFICATION_PREFIX,
  ValidationLogKeys,
  createValidationScript,
  normalizeId,
  readSnapshot,
  toError,
  validationMessages,
} from "../src/form/index.ts";
import { vector_amountTooHigh } from "./vectors/vector.texts.ts";

const Table = defineTable("account", {
  name: "string",
  code: "string",
  creditlimit: "number",
  active: "boolean",
  industry: "choice",
  regions: "choices",
  ownerid: "lookup",
  due: "dateTime",
});

interface Form extends FormTypeBase {
  readonly attributes: "name" | "code" | "creditlimit";
  readonly controls: "name" | "code" | "creditlimit" | "header_name";
  readonly lookups: never;
  readonly tabs: never;
  readonly subgrids: never;
}

const rules = ruleSet(Table, [
  required("name"),
  maxLength("code", 3),
  crossField({
    fields: ["creditlimit"],
    test: (record) => (record.creditlimit ?? 0) <= 100,
    message: vector_amountTooHigh,
    args: () => ({ limit: 100 }),
  }),
]);

function form(spec: Partial<FormSpec> = {}): FakeFormContext {
  return createFormContext({
    entityName: "account",
    attributes: {
      name: { type: "string", value: "Contoso" },
      code: { type: "string", value: null },
      creditlimit: { type: "money", value: 0 },
    },
    controls: { header_name: { attribute: "name" } },
    ...spec,
  });
}

function attribute(context: FakeFormContext, name: string): FakeAttribute {
  return context.data.entity.attributes.get(name) as unknown as FakeAttribute;
}

function notifications(context: FakeFormContext, control: string): string[] {
  return (context.getControl<FakeControl>(control)?.getNotifications() ?? []).map(
    (notification) => `${notification.uniqueId}: ${notification.messages.join("|")}`,
  );
}

async function start(
  context: FakeFormContext,
  fields?: readonly Form["attributes"][],
): Promise<BufferingLogger> {
  const logger = new BufferingLogger();
  const script =
    fields === undefined
      ? createValidationScript<Form>(rules)
      : createValidationScript<Form>(rules, { fields });
  const onLoad = createFormEntry<Form>({
    scripts: [script],
    translations: [...validationMessages, vector_amountTooHigh],
    logger,
  });
  await context.triggerLoad({ handlers: [onLoad] });
  return logger;
}

describe("readSnapshot", () => {
  it("converts every column kind and leaves out columns that are not on the form", () => {
    const context = createFormContext({
      entityName: "account",
      attributes: {
        name: { type: "string", value: "Contoso" },
        creditlimit: { type: "money", value: 12.5 },
        active: { type: "boolean", value: true },
        industry: { type: "optionset", value: 2, options: [{ value: 2, text: "Two" }] },
        regions: {
          type: "multiselectoptionset",
          value: [1, 3],
          options: [
            { value: 1, text: "One" },
            { value: 3, text: "Three" },
          ],
        },
        ownerid: {
          type: "lookup",
          value: [{ id: "{0F8FAD5B-D9CB-469F-A165-70867728950E}", entityType: "systemuser" }],
        },
        due: { type: "datetime", value: new Date(Date.UTC(2024, 4, 1, 8, 30)) },
      },
    });

    expect(readSnapshot(context, Table)).toEqual({
      name: "Contoso",
      creditlimit: 12.5,
      active: true,
      industry: 2,
      regions: [1, 3],
      ownerid: { id: "0f8fad5b-d9cb-469f-a165-70867728950e", logicalName: "systemuser" },
      due: "2024-05-01T08:30:00.000Z",
    });
  });

  it("reads empty lookups and dates as null", () => {
    const context = createFormContext({
      entityName: "account",
      attributes: {
        ownerid: { type: "lookup", value: [] },
        due: { type: "datetime", value: null },
      },
    });
    const other = createFormContext({
      entityName: "account",
      attributes: { ownerid: { type: "lookup", value: null } },
    });

    expect(readSnapshot(context, Table)).toEqual({ ownerid: null, due: null });
    expect(readSnapshot(other, Table)).toEqual({ ownerid: null });
  });

  it("normalizes ids", () => {
    expect(normalizeId("{AB-CD}")).toBe("ab-cd");
    expect(normalizeId("ab")).toBe("ab");
  });
});

describe("toError", () => {
  it("carries key and arguments", () => {
    const failure: ValidationFailure = { key: "a.b", args: { max: 3 }, field: "name" };

    expect(toError(failure).key).toBe("a.b");
    expect(toError(failure).params).toEqual({ max: 3 });
  });
});

describe("createValidationScript", () => {
  it("is named after its table", () => {
    expect(createValidationScript(rules).scriptName).toBe("Validation.account");
  });

  it("shows and clears the notification of a changed column on all its controls", async () => {
    const context = form();
    await start(context);

    attribute(context, "name").simulateUserInput(null);
    const shown = [notifications(context, "name"), notifications(context, "header_name")];
    attribute(context, "name").simulateUserInput("Fabrikam");

    const expected = [
      `${VALIDATION_NOTIFICATION_PREFIX}name: Enter a value. (validation.required)`,
    ];
    expect(shown).toEqual([expected, expected]);
    expect(notifications(context, "name")).toEqual([]);
    expect(notifications(context, "header_name")).toEqual([]);
  });

  it("does not show failures of other columns on change", async () => {
    const context = form();
    await start(context);
    attribute(context, "name").setValue(null);

    attribute(context, "code").simulateUserInput("ok");

    expect(notifications(context, "name")).toEqual([]);
  });

  it("blocks the save with the first failure and shows every failing column", async () => {
    const context = form();
    const logger = await start(context);
    attribute(context, "name").setValue(null);
    attribute(context, "creditlimit").setValue(500);

    const result = await context.triggerSave();

    expect(result.saved).toBe(false);
    expect(notifications(context, "name")).toEqual([
      `${VALIDATION_NOTIFICATION_PREFIX}name: Enter a value. (validation.required)`,
    ]);
    expect(notifications(context, "creditlimit")).toEqual([
      `${VALIDATION_NOTIFICATION_PREFIX}creditlimit: The amount must not exceed 100. (vector.amountTooHigh)`,
    ]);
    expect(context.ui.getFormNotifications().map((item) => item.message)).toEqual([
      "Enter a value. (validation.required)",
    ]);
    const blocked = logger.entries.filter(
      (entry) => entry.message === ValidationLogKeys.saveBlocked,
    );
    expect(blocked.map((entry) => [entry.level, entry.context?.["keys"]])).toEqual([
      ["info", ["validation.required", "vector.amountTooHigh"]],
    ]);
  });

  it("clears the notifications and saves once the record is valid", async () => {
    const context = form();
    await start(context);
    attribute(context, "code").setValue("toolong");
    await context.triggerSave();
    attribute(context, "code").setValue("ok");

    const result = await context.triggerSave();

    expect(result.saved).toBe(true);
    expect(notifications(context, "code")).toEqual([]);
  });

  it("translates into the language of the user", async () => {
    const context = form({ userSettings: { languageId: 1031 } });
    await start(context);

    attribute(context, "code").simulateUserInput("toolong");

    expect(notifications(context, "code")).toEqual([
      `${VALIDATION_NOTIFICATION_PREFIX}code: Geben Sie höchstens 3 Zeichen ein. (validation.maxLength)`,
    ]);
  });

  it("validates on change only the configured columns", async () => {
    const context = form();
    const logger = await start(context, ["code"]);

    attribute(context, "name").simulateUserInput(null);
    attribute(context, "code").simulateUserInput("toolong");

    expect(notifications(context, "name")).toEqual([]);
    expect(notifications(context, "code")).toHaveLength(1);
    expect(logger.entries.filter((entry) => entry.level === "warn")).toEqual([]);
  });

  it("validates a form that lacks some columns of the table", async () => {
    const context = createFormContext({
      entityName: "account",
      attributes: { code: { type: "string", value: "toolong" } },
    });
    await start(context, ["code"]);

    const result = await context.triggerSave();

    expect(result.saved).toBe(false);
    expect(notifications(context, "code")).toHaveLength(1);
  });
});

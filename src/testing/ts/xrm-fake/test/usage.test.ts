// SPDX-License-Identifier: MIT
// The examples in README.md, kept compiling and passing.
import { afterEach, describe, expect, it } from "vitest";
import {
  type FakeFormContext,
  SaveMode,
  createFormContext,
  createXrm,
  installXrm,
} from "../src/index.ts";

// --- Code under test (would normally live in a form script) ---------------------------------

function onCreditLimitChange(context: Xrm.Events.EventContext): void {
  const formContext = context.getFormContext();
  const limit = formContext.getAttribute<Xrm.Attributes.NumberAttribute>("creditlimit");
  const control = formContext.getControl<Xrm.Controls.StandardControl>("creditlimit");
  if ((limit?.getValue() ?? 0) > 1_000_000) {
    control?.setNotification("Credit limit too high.", "creditlimit.max");
  } else {
    control?.clearNotification("creditlimit.max");
  }
}

function onSave(context: Xrm.Events.SaveEventContext): void {
  const name = context.getFormContext().getAttribute("name");
  if (name?.getValue() === null) {
    context.getEventArgs().preventDefault();
  }
}

async function loadParentName(formContext: Xrm.FormContext, webApi: Xrm.WebApi): Promise<string> {
  const parent = formContext.getAttribute<Xrm.Attributes.LookupAttribute>("parentaccountid");
  const [reference] = parent?.getValue() ?? [];
  if (reference === undefined) {
    return "";
  }
  const record = await webApi.retrieveRecord<{ name: string }>(
    "account",
    reference.id,
    "?$select=name",
  );
  return record.name;
}

async function confirmDelete(): Promise<boolean> {
  const result = await Xrm.Navigation.openConfirmDialog({ text: "Delete?" });
  return result.confirmed;
}

// --- Tests ----------------------------------------------------------------------------------

const PARENT_ID = "aaaaaaaa-0000-0000-0000-000000000001";

const form = (): FakeFormContext =>
  createFormContext({
    entityName: "account",
    id: "11111111-1111-1111-1111-111111111111",
    attributes: {
      name: { type: "string", value: "Contoso", requiredLevel: "required" },
      creditlimit: { type: "money", value: 0 },
      parentaccountid: {
        type: "lookup",
        value: [{ id: PARENT_ID, entityType: "account", name: "Parent" }],
      },
    },
    tabs: { general: { sections: { main: { controls: ["name", "creditlimit"] } } } },
  });

describe("README examples", () => {
  afterEach(() => {
    delete (globalThis as { Xrm?: unknown }).Xrm;
  });

  it("tests an OnChange handler", () => {
    const fake = form();
    fake.attribute("creditlimit").addOnChange(onCreditLimitChange);

    fake.attribute("creditlimit").simulateUserInput(2_000_000);

    expect(fake.control("creditlimit").getNotifications()).toEqual([
      { uniqueId: "creditlimit.max", messages: ["Credit limit too high."], level: "ERROR" },
    ]);
  });

  it("tests an OnSave handler", async () => {
    const fake = form();
    fake.data.entity.addOnSave(onSave);
    fake.attribute("name").setValue(null);

    const result = await fake.triggerSave({ saveMode: SaveMode.SaveAndClose });

    expect(result.defaultPrevented).toBe(true);
  });

  it("tests Web API access", async () => {
    const xrm = createXrm();
    xrm.WebApi.addRecord("account", { accountid: PARENT_ID, name: "Parent Ltd." });

    expect(await loadParentName(form(), xrm.WebApi)).toBe("Parent Ltd.");
    expect(xrm.WebApi.callCount("retrieveRecord")).toBe(1);
  });

  it("tests code that reads the global Xrm", async () => {
    const { xrm, uninstall } = installXrm(globalThis);
    xrm.Navigation.answerConfirmDialogs(true);

    expect(await confirmDelete()).toBe(true);
    uninstall();
  });
});

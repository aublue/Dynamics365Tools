// SPDX-License-Identifier: MIT
import { describe, expect, it, vi } from "vitest";
import { FormType, createFormContext } from "../src/index.ts";
import { accountForm } from "./fixtures.ts";

describe("tabs and sections", () => {
  it("builds tabs with sections and their controls", () => {
    const form = accountForm();
    const general = form.tab("general");

    expect(form.ui.tabs.get().map((tab) => tab.getName())).toEqual(["general", "notes"]);
    expect(general.sections.get().map((section) => section.getName())).toEqual([
      "summary",
      "details",
    ]);
    expect(
      form
        .section("general", "summary")
        .controls.get()
        .map((control) => control.getName()),
    ).toEqual(["name", "primarycontactid", "contacts"]);
    expect(form.section("general", "summary").controls.get("contacts")).toBe(
      form.gridControl("contacts"),
    );
    expect(form.section("general", "summary").getParent()).toBe(general);
    expect(general.getParent()).toBe(form.ui);
  });

  it("manages tab visibility, label, focus and display state", () => {
    const form = accountForm();
    const notes = form.tab("notes");

    expect([notes.getVisible(), notes.getDisplayState(), notes.getLabel()]).toEqual([
      false,
      "collapsed",
      "notes",
    ]);
    notes.setVisible(true);
    notes.setLabel("Notes");
    notes.setFocus();

    expect([notes.getVisible(), notes.getLabel(), notes.hasFocus()]).toEqual([true, "Notes", true]);
    expect(form.tab("general").getDisplayState()).toBe("expanded");
    expect(form.tab("general").hasFocus()).toBe(false);
  });

  /* eslint-disable @typescript-eslint/no-deprecated -- the fake keeps the deprecated setDisplayState working for code that still calls it */
  it("fires TabStateChange when the display state changes and on demand", () => {
    const tab = accountForm().tab("general");
    const states: string[] = [];
    const handler = (): void => {
      states.push(tab.getDisplayState());
    };
    tab.addTabStateChange(handler);

    tab.setDisplayState("collapsed");
    tab.setDisplayState("collapsed");
    tab.triggerTabStateChange();
    tab.removeTabStateChange(handler);
    tab.setDisplayState("expanded");

    expect(states).toEqual(["collapsed", "collapsed"]);
  });
  /* eslint-enable @typescript-eslint/no-deprecated */

  it("manages section visibility and label", () => {
    const section = accountForm().section("general", "details");

    expect([section.getVisible(), section.getLabel()]).toEqual([true, "Details"]);
    section.setVisible(false);
    section.setLabel("More");
    expect([section.getVisible(), section.getLabel()]).toEqual([false, "More"]);
  });

  it("uses the section name as default label and honours visibility", () => {
    const form = createFormContext({
      entityName: "account",
      tabs: { t: { label: "T", sections: { s: { visible: false } } } },
    });

    expect(form.section("t", "s").getLabel()).toBe("s");
    expect(form.section("t", "s").getVisible()).toBe(false);
    expect(form.tab("t").getLabel()).toBe("T");
  });
});

describe("form ui", () => {
  it("sets and clears form notifications", () => {
    const ui = accountForm().ui;

    expect(ui.setFormNotification("Saved", "INFO", "info")).toBe(true);
    ui.setFormNotification("Broken", "ERROR", "error");
    expect(ui.getFormNotifications()).toEqual([
      { uniqueId: "info", message: "Saved", level: "INFO" },
      { uniqueId: "error", message: "Broken", level: "ERROR" },
    ]);

    expect(ui.clearFormNotification("info")).toBe(true);
    expect(ui.clearFormNotification("info")).toBe(false);
    expect(ui.getFormNotifications()).toHaveLength(1);
  });

  it("reports the form type: update with an id, create without, or as configured", () => {
    expect(accountForm().ui.getFormType()).toBe(FormType.Update);
    expect(createFormContext({ entityName: "account" }).ui.getFormType()).toBe(FormType.Create);
    expect(
      createFormContext({ entityName: "account", formType: FormType.ReadOnly }).ui.getFormType(),
    ).toBe(3);
  });

  it("offers a form selector stub that records navigation", () => {
    const form = accountForm({
      forms: [
        { id: "main", label: "Main" },
        { id: "sales", label: "Sales", visible: false },
      ],
    });
    const selector = form.ui.formSelector;
    const sales = selector.items.get("sales");

    expect(selector.getCurrentItem().getLabel()).toBe("Main");
    expect(sales?.getVisible()).toBe(false);
    sales?.setVisible(true);
    sales?.navigate();

    expect(sales?.getVisible()).toBe(true);
    expect(sales?.getId()).toBe("sales");
    expect(selector.getNavigations()).toEqual(["sales"]);
  });

  it("has a default form and rejects an empty form list", () => {
    expect(accountForm().ui.formSelector.getCurrentItem().getLabel()).toBe("Information");
    expect(() => accountForm({ forms: [] }).ui.formSelector.getCurrentItem()).toThrow(
      "The fake form selector has no forms.",
    );
  });

  it("records close, ribbon refreshes and the form entity name", () => {
    const ui = accountForm().ui;

    expect(ui.isClosed()).toBe(false);
    expect(ui.getFormEntityName()).toBeUndefined();
    ui.close();
    ui.refreshRibbon();
    ui.setFormEntityName("Customer");

    expect(ui.isClosed()).toBe(true);
    expect(ui.ribbonRefreshCount).toBe(1);
    expect(ui.getFormEntityName()).toBe("Customer");
    expect([ui.getViewPortWidth(), ui.getViewPortHeight()]).toEqual([1920, 1080]);
  });

  it("keeps header, footer and process control state", () => {
    const ui = accountForm().ui;
    ui.headerSection.setBodyVisible(false);
    ui.headerSection.setCommandBarVisible(false);
    ui.headerSection.setTabNavigatorVisible(false);
    ui.footerSection.setVisible(false);
    ui.process.setVisible(false);
    ui.process.setDisplayState("collapsed");

    expect([
      ui.headerSection.getBodyVisible(),
      ui.headerSection.getCommandBarVisible(),
      ui.headerSection.getTabNavigatorVisible(),
      ui.footerSection.getVisible(),
      ui.process.getVisible(),
      ui.process.getDisplayState(),
    ]).toEqual([false, false, false, false, false, "collapsed"]);
    expect(() => {
      ui.process.reflow(true, "a", "b");
    }).toThrow("formContext.ui.process.reflow is not supported");
  });

  it("has empty quick form and navigation collections", () => {
    const ui = accountForm().ui;

    expect(ui.quickForms.get("quick")).toBeNull();
    expect(ui.navigation.items.get("nav")).toBeNull();
  });

  it("registers and removes load and loaded handlers", async () => {
    const form = accountForm();
    const onLoad = vi.fn();
    const loaded = vi.fn();
    form.ui.addOnLoad(onLoad);
    form.ui.addLoaded(loaded);
    await form.triggerLoad();
    form.ui.removeOnLoad(onLoad);
    form.ui.removeLoaded(loaded);
    await form.triggerLoad();

    expect(onLoad).toHaveBeenCalledTimes(1);
    expect(loaded).toHaveBeenCalledTimes(1);
  });
});

// SPDX-License-Identifier: MIT
import { describe, expect, it, vi } from "vitest";
import { type FakeControl, XrmFakeError, createFormContext } from "../src/index.ts";
import { accountForm } from "./fixtures.ts";

describe("field controls", () => {
  it("creates a control for every column and binds extra controls", () => {
    const form = accountForm();
    const name = form.attribute("name");

    expect(name.controls.getLength()).toBe(2);
    expect(name.controls.get().map((control) => control.getName())).toEqual([
      "header_name",
      "name",
    ]);
    expect(form.control("header_name").getAttribute()).toBe(name);
    expect(name.controls.get("header_name")).toBe(form.control("header_name"));
    expect(form.getControl("description")?.getName()).toBe("description");
  });

  it("manages visibility, disabled state, label and focus", () => {
    const form = createFormContext({
      entityName: "account",
      attributes: { name: { type: "string" } },
      controls: { name: { attribute: "name", visible: false, disabled: true, label: "Name" } },
    });
    const control = form.control("name");

    expect([control.getVisible(), control.getDisabled(), control.getLabel()]).toEqual([
      false,
      true,
      "Name",
    ]);
    control.setVisible(true);
    control.setDisabled(false);
    control.setLabel("Account name");
    control.setFocus();

    expect([control.getVisible(), control.getDisabled(), control.getLabel()]).toEqual([
      true,
      false,
      "Account name",
    ]);
    expect(control.hasFocus()).toBe(true);
  });

  it("uses the control name as default label and is enabled and visible by default", () => {
    const control = accountForm().control("description");

    expect([control.getLabel(), control.getVisible(), control.getDisabled()]).toEqual([
      "description",
      true,
      false,
    ]);
    expect(control.hasFocus()).toBe(false);
  });

  it("reports control types by column type", () => {
    const form = accountForm();

    expect(form.control("name").getControlType()).toBe("standard");
    expect(form.control("primarycontactid").getControlType()).toBe("lookup");
    expect(form.control("industrycode").getControlType()).toBe("optionset");
    expect(form.control("categories").getControlType()).toBe("optionset");
    expect(form.gridControl("contacts").getControlType()).toBe("subgrid");
  });

  it("returns the section a control is placed in", () => {
    const form = accountForm();

    expect(form.control("name").getParent()).toBe(form.section("general", "summary"));
    expect(() => form.control("description").getParent()).toThrow(
      "Control 'description' is not placed in any section",
    );
  });

  it("sets, adds and clears notifications", () => {
    const control = accountForm().control("name");

    expect(control.setNotification("Required", "req")).toBe(true);
    control.addNotification({
      uniqueId: "hint",
      messages: ["Consider a longer name"],
      notificationLevel: "RECOMMENDATION",
      actions: [{ message: "Fix", actions: [vi.fn()] }],
    });
    control.addNotification({ uniqueId: "plain", messages: ["Plain"] });

    expect(control.getNotifications()).toStrictEqual([
      { uniqueId: "req", messages: ["Required"], level: "ERROR" },
      {
        uniqueId: "hint",
        messages: ["Consider a longer name"],
        level: "RECOMMENDATION",
        actions: [{ message: "Fix", actions: [expect.any(Function)] }],
      },
      { uniqueId: "plain", messages: ["Plain"], level: "ERROR" },
    ]);

    expect(control.clearNotification("req")).toBe(true);
    expect(control.clearNotification("req")).toBe(false);
    expect(control.getNotifications()).toHaveLength(2);
    expect(control.clearNotification()).toBe(true);
    expect(control.getNotifications()).toEqual([]);
  });

  it("runs output change handlers and reports no outputs", () => {
    const control = accountForm().control("name");
    const handler = vi.fn();
    control.addOnOutputChange(handler);
    control.triggerOutputChange();
    control.removeOnOutputChange(handler);
    control.triggerOutputChange();

    expect(handler).toHaveBeenCalledTimes(1);
    expect(control.getOutputs()).toEqual({});
  });

  it("toggles show time on date controls only", () => {
    const form = createFormContext({
      entityName: "account",
      attributes: {
        onlydate: { type: "datetime" },
        withtime: { type: "datetime", format: "datetime" },
      },
    });

    expect(form.control("onlydate").getShowTime()).toBe(false);
    expect(form.control("withtime").getShowTime()).toBe(true);
    form.control("onlydate").setShowTime(true);
    expect(form.control("onlydate").getShowTime()).toBe(true);
    expect(() => {
      accountForm().control("name").setShowTime(true);
    }).toThrow("setShowTime is only available on datetime controls");
  });
});

describe("lookup controls", () => {
  it("runs PreSearch handlers and returns the filters they add", () => {
    const form = accountForm();
    const lookup = form.control("primarycontactid");
    lookup.addPreSearch((context) => {
      const control = context.getEventSource() as Xrm.Controls.LookupControl;
      control.addCustomFilter(
        '<filter><condition attribute="statecode" operator="eq" value="0"/></filter>',
      );
      control.addCustomFilter("<filter/>", "contact");
    });

    expect(lookup.triggerPreSearch()).toStrictEqual([
      { filter: '<filter><condition attribute="statecode" operator="eq" value="0"/></filter>' },
      { filter: "<filter/>", entityLogicalName: "contact" },
    ]);
    expect(lookup.getCustomFilters()).toHaveLength(2);
  });

  it("discards filters of an earlier search and stops calling removed handlers", () => {
    const lookup = accountForm().control("primarycontactid");
    const handler = (): void => {
      lookup.addCustomFilter("<filter/>");
    };
    lookup.addPreSearch(handler);
    lookup.triggerPreSearch();
    lookup.removePreSearch(handler);

    expect(lookup.triggerPreSearch()).toEqual([]);
  });

  it("manages custom views, default view and entity types", () => {
    const lookup = accountForm().control("primarycontactid");
    lookup.addCustomView("{view}", "contact", "Active", "<fetch/>", "<grid/>", true);
    lookup.setDefaultView("{default}");
    lookup.setEntityTypes(["contact", "account"]);

    expect(lookup.getCustomViews()).toEqual([
      {
        viewId: "{view}",
        entityName: "contact",
        viewDisplayName: "Active",
        fetchXml: "<fetch/>",
        layoutXml: "<grid/>",
        isDefault: true,
      },
    ]);
    expect(lookup.getDefaultView()).toBe("{default}");
    expect(lookup.getEntityTypes()).toEqual(["contact", "account"]);
  });

  it("starts without filters and with an empty default view", () => {
    const lookup = accountForm().control("primarycontactid");

    expect(lookup.getCustomFilters()).toEqual([]);
    expect(lookup.getCustomViews()).toEqual([]);
    expect(lookup.getDefaultView()).toBe("");
  });

  it("reports the exact error for time members on other controls", () => {
    expect(() => accountForm().control("name").getShowTime()).toThrow(
      "getShowTime is only available on datetime controls; 'name' is bound to a string column.",
    );
  });

  it("starts with the column targets as entity types", () => {
    expect(accountForm().control("primarycontactid").getEntityTypes()).toEqual(["contact"]);
  });

  it("simulates lookup tag clicks", () => {
    const lookup = accountForm().control("primarycontactid");
    const tags: Xrm.TagValue[] = [];
    const blocker: Xrm.Events.LookupTagClickHandler = (context) => {
      const args = context.getEventArgs();
      tags.push(args.getTagValue());
      args.preventDefault();
      tags.push({ ...args.getTagValue(), name: String(args.isDefaultPrevented()) });
    };
    lookup.addOnLookupTagClick(blocker);

    expect(lookup.triggerLookupTagClick({ id: "1", entityType: "contact", name: "A" })).toBe(true);
    expect(tags).toEqual([
      { id: "1", entityType: "contact", name: "A", fieldName: "primarycontactid" },
      { id: "1", entityType: "contact", name: "true", fieldName: "primarycontactid" },
    ]);

    lookup.removeOnLookupTagClick(blocker);
    expect(lookup.triggerLookupTagClick({ id: "1", entityType: "contact" })).toBe(false);
  });

  const lookupMembers: Readonly<Record<string, (control: FakeControl) => unknown>> = {
    addPreSearch: (control) => {
      control.addPreSearch(vi.fn());
    },
    addCustomFilter: (control) => {
      control.addCustomFilter("<filter/>");
    },
    triggerPreSearch: (control) => control.triggerPreSearch(),
    addCustomView: (control) => {
      control.addCustomView("v", "contact", "View", "<fetch/>", "<grid/>", false);
    },
    getEntityTypes: (control) => control.getEntityTypes(),
    setEntityTypes: (control) => {
      control.setEntityTypes([]);
    },
    triggerLookupTagClick: (control) =>
      control.triggerLookupTagClick({ id: "1", entityType: "contact" }),
  };

  it.each(Object.entries(lookupMembers))("rejects %s on non-lookup controls", (member, call) => {
    expect(() => call(accountForm().control("name"))).toThrow(
      `${member} is only available on lookup controls; 'name' is bound to a string column.`,
    );
  });
});

describe("option set controls", () => {
  it("starts with the column options and can add, remove and clear them", () => {
    const control = accountForm().control("industrycode");

    expect(control.getOptions()).toHaveLength(2);
    control.addOption({ value: 3, text: "Brokers" });
    control.addOption({ value: 0, text: "None" }, 0);
    control.removeOption(1);

    expect(control.getOptions().map((option) => option.value)).toEqual([0, 2, 3]);
    expect(control.getAttribute<Xrm.Attributes.OptionSetAttribute>().getOptions()).toHaveLength(2);

    control.clearOptions();
    expect(control.getOptions()).toEqual([]);
  });

  it("throws for option members on other controls", () => {
    expect(() => accountForm().control("name").getOptions()).toThrow(XrmFakeError);
  });
});

describe("subgrid controls", () => {
  it("records refreshes and runs OnLoad handlers when triggered", () => {
    const form = accountForm();
    const grid = form.gridControl("contacts");
    const onLoad = vi.fn();
    grid.addOnLoad(onLoad);

    grid.refresh();
    grid.refresh();
    grid.refreshRibbon();
    grid.triggerLoad();
    grid.removeOnLoad(onLoad);
    grid.triggerLoad();

    expect(grid.refreshCount).toBe(2);
    expect(grid.ribbonRefreshCount).toBe(1);
    expect(onLoad).toHaveBeenCalledTimes(1);
  });

  it("reports its table, label, visibility and an empty grid", () => {
    const grid = accountForm().gridControl("contacts");
    grid.setVisible(false);
    grid.setLabel("Related");

    expect(grid.getEntityName()).toBe("contact");
    expect(grid.getContextType()).toBe(4);
    expect(grid.getFetchXml()).toBe("");
    expect([grid.getVisible(), grid.getLabel(), grid.getName()]).toEqual([
      false,
      "Related",
      "contacts",
    ]);
    expect(grid.getGrid().getRows().getLength()).toBe(0);
    expect(grid.getGrid().getSelectedRows().get()).toEqual([]);
    expect(grid.getGrid().getTotalRecordCount()).toBe(0);
  });

  it("defaults the table name to empty and throws for unsupported members", () => {
    const form = createFormContext({
      entityName: "account",
      controls: { grid: { type: "subgrid" } },
    });
    const grid = form.gridControl("grid");

    expect(grid.getEntityName()).toBe("");
    expect(() => grid.getRelationship()).toThrow("grid.getRelationship is not supported");
    expect(() => grid.getUrl()).toThrow("grid.getUrl is not supported");
    expect(() => grid.getViewSelector()).toThrow("grid.getViewSelector is not supported");
    expect(() => {
      grid.openRelatedGrid();
    }).toThrow("grid.openRelatedGrid is not supported");
  });
});

describe("control lookups on the form", () => {
  it("finds controls by name, index and predicate", () => {
    const form = accountForm();

    expect(form.getControl(0)?.getName()).toBe("header_name");
    expect(form.getControl((control) => control.getName().startsWith("header_"))).toHaveLength(1);
    expect(form.getControl()).toHaveLength(13);
    expect(form.getControl("missing")).toBeNull();
  });

  it("throws clear errors for missing or mistyped parts", () => {
    const form = accountForm();

    expect(() => form.attribute("missing")).toThrow(
      "The fake form has no attribute named 'missing'.",
    );
    expect(() => form.control("contacts")).toThrow("no field control named 'contacts'");
    expect(() => form.gridControl("name")).toThrow("no subgrid control named 'name'");
    expect(() => form.tab("missing")).toThrow("no tab named 'missing'");
    expect(() => form.section("general", "missing")).toThrow("no section named 'missing'");
  });

  it("rejects controls bound to unknown columns and sections listing unknown controls", () => {
    expect(() =>
      createFormContext({ entityName: "account", controls: { x: { attribute: "missing" } } }),
    ).toThrow("no attribute named 'missing'");
    expect(() =>
      createFormContext({
        entityName: "account",
        tabs: { t: { sections: { s: { controls: ["ghost"] } } } },
      }),
    ).toThrow("no control named 'ghost'");
  });
});

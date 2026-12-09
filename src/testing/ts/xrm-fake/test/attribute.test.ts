// SPDX-License-Identifier: MIT
import { describe, expect, it, vi } from "vitest";
import { type FakeAttribute, XrmFakeError, createFormContext } from "../src/index.ts";
import { CONTACT_ID, accountForm } from "./fixtures.ts";

describe("attribute values", () => {
  it("returns the configured value and its type", () => {
    const form = accountForm();
    const name = form.getAttribute<Xrm.Attributes.StringAttribute>("name");

    expect(name?.getValue()).toBe("Contoso");
    expect(name?.getAttributeType()).toBe("string");
    expect(name?.getName()).toBe("name");
  });

  it("defaults the value to null", () => {
    const form = createFormContext({
      entityName: "account",
      attributes: { name: { type: "string" } },
    });

    expect(form.attribute("name").getValue()).toBeNull();
  });

  it("does not fire OnChange on setValue but marks the column dirty", () => {
    const form = accountForm();
    const name = form.attribute("name");
    const onChange = vi.fn();
    name.addOnChange(onChange);

    name.setValue("Fabrikam");

    expect(onChange).not.toHaveBeenCalled();
    expect(name.getValue()).toBe("Fabrikam");
    expect(name.getIsDirty()).toBe(true);
    expect(form.data.entity.getIsDirty()).toBe(true);
    expect(form.data.getIsDirty()).toBe(true);
  });

  it("is no longer dirty when the original value is restored", () => {
    const name = accountForm().attribute("name");
    name.setValue("Fabrikam");
    name.setValue("Contoso");

    expect(name.getIsDirty()).toBe(false);
  });

  it("fires OnChange handlers with an event context whose source is the column", () => {
    const form = accountForm();
    const name = form.attribute("name");
    const seen: unknown[] = [];
    name.addOnChange((context) => {
      seen.push(context.getEventSource(), context.getFormContext(), context.getDepth());
    });

    name.fireOnChange();

    expect(seen).toEqual([name, form, 1]);
  });

  it("simulates user input by setting the value and firing OnChange", () => {
    const name = accountForm().attribute("name");
    const values: unknown[] = [];
    name.addOnChange((context) => {
      values.push((context.getEventSource() as Xrm.Attributes.StringAttribute).getValue());
    });

    name.simulateUserInput("Typed");

    expect(values).toEqual(["Typed"]);
  });

  it("removes OnChange handlers and registers each handler once", () => {
    const name = accountForm().attribute("name");
    const handler = vi.fn();
    name.addOnChange(handler);
    name.addOnChange(handler);
    name.fireOnChange();
    name.removeOnChange(handler);
    name.removeOnChange(handler);
    name.fireOnChange();

    expect(handler).toHaveBeenCalledTimes(1);
  });

  it("returns copies so callers cannot change the stored value", () => {
    const form = accountForm();
    const lookup = form.attribute("primarycontactid");
    const value = lookup.getValue() as Xrm.LookupValue[];
    value[0] = { id: "x", entityType: "y" };
    const date = form.attribute("lastonholdtime");
    (date.getValue() as Date).setFullYear(1999);

    expect((lookup.getValue() as Xrm.LookupValue[])[0]?.id).toBe(CONTACT_ID);
    expect((date.getValue() as Date).getUTCFullYear()).toBe(2026);
  });

  it.each([
    ["name", 5],
    ["description", 5],
    ["numberofemployees", 1.5],
    ["numberofemployees", "10"],
    ["revenue", Number.NaN],
    ["donotemail", "yes"],
    ["industrycode", "1"],
    ["categories", 1],
    ["lastonholdtime", "2026-01-01"],
    ["lastonholdtime", new Date("invalid")],
    ["primarycontactid", { id: "1", entityType: "contact" }],
    ["primarycontactid", [{ id: 1, entityType: "contact" }]],
    ["primarycontactid", [null]],
  ])("rejects a value of the wrong shape for %s (%s)", (attributeName, value) => {
    const attribute = accountForm().attribute(attributeName);

    expect(() => {
      attribute.setValue(value as never);
    }).toThrow(XrmFakeError);
  });

  it("rejects option values that are not defined", () => {
    const form = accountForm();

    expect(() => {
      form.attribute("industrycode").setValue(3);
    }).toThrow("has no option with value 3");
    expect(() => {
      form.attribute("categories").setValue([1, 4, 5]);
    }).toThrow("has no option with value 4, 5");
  });

  it("rejects an invalid initial value", () => {
    expect(() =>
      createFormContext({
        entityName: "account",
        attributes: { count: { type: "integer", value: 1.5 } },
      }),
    ).toThrow("Attribute 'count' of type 'integer' cannot hold 1.5.");
  });

  it("accepts null for every type", () => {
    const form = accountForm();
    form.data.attributes.forEach((attribute) => {
      attribute.setValue(null);
    });

    expect(form.getAttribute().every((attribute) => attribute.getValue() === null)).toBe(true);
  });

  it("compares dates, multi-select values and lookups by value for dirty tracking", () => {
    const form = accountForm();
    form.attribute("lastonholdtime").setValue(new Date("2026-01-01T00:00:00Z"));
    form.attribute("categories").setValue([1]);
    form
      .attribute("primarycontactid")
      .setValue([{ id: `{${CONTACT_ID.toUpperCase()}}`, entityType: "contact" }]);

    expect(form.data.entity.getIsDirty()).toBe(false);

    form.attribute("categories").setValue([2]);
    form.attribute("primarycontactid").setValue([{ id: CONTACT_ID, entityType: "account" }]);

    expect(form.attribute("categories").getIsDirty()).toBe(true);
    expect(form.attribute("primarycontactid").getIsDirty()).toBe(true);
  });

  it("treats lookups of different length as different", () => {
    const lookup = accountForm().attribute("primarycontactid");
    lookup.setValue([]);

    expect(lookup.getIsDirty()).toBe(true);
  });
});

describe("attribute metadata", () => {
  it("manages required level and submit mode", () => {
    const form = accountForm();
    const name = form.attribute("name");
    const description = form.attribute("description");

    expect(name.getRequiredLevel()).toBe("required");
    expect(description.getRequiredLevel()).toBe("none");
    expect(description.getSubmitMode()).toBe("dirty");

    description.setRequiredLevel("recommended");
    description.setSubmitMode("always");

    expect(description.getRequiredLevel()).toBe("recommended");
    expect(description.getSubmitMode()).toBe("always");
  });

  it("honours a configured submit mode", () => {
    const form = createFormContext({
      entityName: "account",
      attributes: { name: { type: "string", submitMode: "never" } },
    });

    expect(form.attribute("name").getSubmitMode()).toBe("never");
  });

  it("reports formats", () => {
    const form = accountForm();

    expect(form.attribute("name").getFormat()).toBe("text");
    expect(form.attribute("description").getFormat()).toBe("textarea");
    expect(form.attribute("numberofemployees").getFormat()).toBe("none");
    expect(form.attribute("lastonholdtime").getFormat()).toBe("date");
    expect(form.attribute("industrycode").getFormat()).toBeNull();
    const custom = createFormContext({
      entityName: "account",
      attributes: { email: { type: "string", format: "email" } },
    });
    expect(custom.attribute("email").getFormat()).toBe("email");
  });

  it("reports number limits and precision", () => {
    const form = accountForm();
    const employees = form.attribute("numberofemployees");
    const rate = form.attribute("exchangerate");
    const revenue = form.attribute("revenue");

    expect([employees.getMin(), employees.getMax()]).toEqual([0, 1000]);
    expect([revenue.getMin(), revenue.getMax()]).toEqual([
      Number.MIN_SAFE_INTEGER,
      Number.MAX_SAFE_INTEGER,
    ]);
    expect(rate.getPrecision()).toBe(4);
    expect(revenue.getPrecision()).toBe(2);
    rate.setPrecision(2);
    expect(rate.getPrecision()).toBe(2);
  });

  it("reports text length, lookup details, parent and privileges", () => {
    const form = accountForm();
    const limited = createFormContext({
      entityName: "account",
      attributes: { code: { type: "string", maxLength: 10 } },
    });

    expect(form.attribute("name").getMaxLength()).toBe(100);
    expect(form.attribute("description").getMaxLength()).toBe(100);
    expect(limited.attribute("code").getMaxLength()).toBe(10);
    expect(form.attribute("primarycontactid").getIsPartyList()).toBe(false);
    expect(form.attribute("primarycontactid").getTargets()).toEqual(["contact"]);
    expect(form.attribute("name").getParent()).toBe(form.data.entity);
    expect(form.attribute("name").getUserPrivilege()).toEqual({
      canRead: true,
      canUpdate: true,
      canCreate: true,
    });
  });

  it("reports party lists and lookups without targets", () => {
    const form = createFormContext({
      entityName: "email",
      attributes: { to: { type: "lookup", isPartyList: true } },
    });

    expect(form.attribute("to").getIsPartyList()).toBe(true);
    expect(form.attribute("to").getTargets()).toEqual([]);
  });

  it("records validity set through setIsValid", () => {
    const form = accountForm();
    const name = form.attribute("name");

    name.setIsValid(false, "Too short");
    expect(name.getValidity()).toEqual({ isValid: false, message: "Too short" });
    expect(form.data.entity.isValid()).toBe(false);
    expect(form.data.isValid()).toBe(false);

    name.setIsValid(true);
    expect(name.getValidity()).toStrictEqual({ isValid: true });
    expect(form.data.isValid()).toBe(true);
  });

  it("keeps the value the form was loaded with as initial value", () => {
    const industry = accountForm().attribute("industrycode");
    industry.setValue(2);

    expect(industry.getInitialValue()).toBe(1);
  });

  const typeSpecificMembers: Readonly<Record<string, (attribute: FakeAttribute) => unknown>> = {
    getMaxLength: (attribute) => attribute.getMaxLength(),
    getMin: (attribute) => attribute.getMin(),
    getMax: (attribute) => attribute.getMax(),
    getPrecision: (attribute) => attribute.getPrecision(),
    setPrecision: (attribute) => {
      attribute.setPrecision(1);
    },
    getIsPartyList: (attribute) => attribute.getIsPartyList(),
    getTargets: (attribute) => attribute.getTargets(),
    getOptions: (attribute) => attribute.getOptions(),
    getOption: (attribute) => attribute.getOption(1),
    getSelectedOption: (attribute) => attribute.getSelectedOption(),
    getText: (attribute) => attribute.getText(),
  };

  it.each(Object.entries(typeSpecificMembers))(
    "throws when %s is used on a column of another type",
    (member, call) => {
      const attributeName = member === "getMaxLength" ? "numberofemployees" : "name";
      const attribute = accountForm().attribute(attributeName);

      expect(() => call(attribute)).toThrow(
        `${member} is not available on attribute '${attributeName}'`,
      );
    },
  );
});

describe("option set attributes", () => {
  it("returns options, the selected option and its text", () => {
    const industry = accountForm().attribute("industrycode");

    expect(industry.getOptions()).toEqual([
      { value: 1, text: "Accounting" },
      { value: 2, text: "Consulting" },
    ]);
    expect(industry.getSelectedOption()).toEqual({ value: 1, text: "Accounting" });
    expect(industry.getText()).toBe("Accounting");
    expect(industry.getOption(2)).toEqual({ value: 2, text: "Consulting" });
    expect(industry.getOption("Consulting")).toEqual({ value: 2, text: "Consulting" });
    expect(industry.getOption(9)).toBeNull();
  });

  it("returns null text and option without a value", () => {
    const industry = accountForm().attribute("industrycode");
    industry.setValue(null);

    expect(industry.getSelectedOption()).toBeNull();
    expect(industry.getText()).toBeNull();
  });

  it("supports multi-select option sets", () => {
    const categories = accountForm().attribute("categories");
    categories.setValue([2, 1]);

    expect(categories.getSelectedOption()).toEqual([
      { value: 2, text: "Standard" },
      { value: 1, text: "Preferred" },
    ]);
    expect(categories.getText()).toEqual(["Standard", "Preferred"]);
  });

  it("supports two-option (boolean) columns", () => {
    const flag = accountForm().attribute("donotemail");
    flag.setValue(true);

    expect(flag.getValue()).toBe(true);
    expect(flag.getAttributeType()).toBe("boolean");
  });
});

// SPDX-License-Identifier: MIT
import { beforeEach, describe, expect, it } from "vitest";
import {
  FakeDataSet,
  PcfFakeError,
  dataSetProperty,
  dateTimeProperty,
  decimalProperty,
  inputsFor,
  lookupProperty,
  optionSetProperty,
  stringProperty,
  twoOptionsProperty,
  wholeNumberProperty,
} from "../src/index.ts";
import type { IInputs } from "./fixtures.ts";

describe("property factories", () => {
  it("builds a string property", () => {
    expect(stringProperty("abc")).toStrictEqual({
      type: "SingleLine.Text",
      raw: "abc",
      formatted: "abc",
      error: false,
      errorMessage: "",
    });
    expect(stringProperty(null)).toStrictEqual({
      type: "SingleLine.Text",
      raw: null,
      error: false,
      errorMessage: "",
    });
  });

  it("applies the options", () => {
    const security = { editable: false, readable: true, secured: true };
    const attributes = {
      MaxLength: 5,
    } as ComponentFramework.PropertyHelper.FieldPropertyMetadata.StringMetadata;
    expect(
      stringProperty("abc", {
        formatted: "ABC",
        error: true,
        errorMessage: "bad",
        security,
        attributes,
        type: "SingleLine.Email",
      }),
    ).toEqual({
      type: "SingleLine.Email",
      raw: "abc",
      formatted: "ABC",
      error: true,
      errorMessage: "bad",
      security,
      attributes,
    });
  });

  it("builds number properties", () => {
    expect(wholeNumberProperty(5)).toEqual({
      type: "Whole.None",
      raw: 5,
      formatted: "5",
      error: false,
      errorMessage: "",
    });
    expect(wholeNumberProperty(0).formatted).toBe("0");
    expect(wholeNumberProperty(null)).not.toHaveProperty("formatted");
    expect(decimalProperty(1.5, { formatted: "1,50" })).toMatchObject({
      type: "Decimal",
      raw: 1.5,
      formatted: "1,50",
    });
  });

  it("builds a two options property", () => {
    expect(twoOptionsProperty(false)).toMatchObject({
      type: "TwoOptions",
      raw: false,
      formatted: "false",
    });
    expect(twoOptionsProperty(true).raw).toBe(true);
  });

  it("builds an option set property and shows the label of the selected option", () => {
    const attributes = {
      Options: [
        { Label: "Open", Value: 1, Color: "" },
        { Label: "Closed", Value: 2, Color: "" },
      ],
      DefaultValue: 1,
    } as ComponentFramework.PropertyHelper.FieldPropertyMetadata.OptionSetMetadata;
    expect(optionSetProperty(2, { attributes })).toMatchObject({
      type: "OptionSet",
      raw: 2,
      formatted: "Closed",
    });
    expect(optionSetProperty(3, { attributes })).not.toHaveProperty("formatted");
    expect(optionSetProperty(null)).toMatchObject({ raw: null });
    expect(optionSetProperty(1)).not.toHaveProperty("formatted");
  });

  it("builds a date property with the ISO instant as display text", () => {
    const date = new Date("2026-01-02T03:04:05.000Z");
    expect(dateTimeProperty(date)).toMatchObject({
      type: "DateAndTime.DateAndTime",
      raw: date,
      formatted: "2026-01-02T03:04:05.000Z",
    });
    expect(dateTimeProperty(null)).not.toHaveProperty("formatted");
  });

  it("builds a lookup property", () => {
    const owner = { id: "1", entityType: "systemuser", name: "Ada" };
    const property = lookupProperty([owner]);
    expect(property).toMatchObject({ type: "Lookup.Simple", raw: [owner], formatted: "Ada" });
    expect(property.getTargetEntityType()).toBe("systemuser");
    expect(property.getViewId()).toBe("");
    const empty = lookupProperty([], { targetEntityType: "account", viewId: "v" });
    expect(empty.raw).toEqual([]);
    expect(empty).not.toHaveProperty("formatted");
    expect(empty.getTargetEntityType()).toBe("account");
    expect(empty.getViewId()).toBe("v");
    expect(lookupProperty([]).getTargetEntityType()).toBe("");
  });

  it("copies the lookup values", () => {
    const values = [{ id: "1", entityType: "account" }];
    const property = lookupProperty(values);
    values.push({ id: "2", entityType: "account" });
    expect(property.raw).toHaveLength(1);
  });
});

describe("dataSetProperty", () => {
  const rows = [
    { id: "r1", values: { name: "A", amount: 5 }, formatted: { amount: "5.00" }, name: "Row A" },
    { id: "r2", values: { name: "B", tags: [1, 2], flag: false } },
  ];
  let dataSet: FakeDataSet;
  beforeEach(() => {
    dataSet = dataSetProperty({
      rows,
      columns: [
        { name: "name", displayName: "Name", dataType: "SingleLine.Text" },
        { name: "amount" },
      ],
      targetEntityType: "account",
      viewId: "view",
      title: "Accounts",
    });
  });

  it("exposes records, columns and metadata", () => {
    expect(dataSet.sortedRecordIds).toEqual(["r1", "r2"]);
    expect(Object.keys(dataSet.records)).toEqual(["r1", "r2"]);
    expect(dataSet.columns).toEqual([
      {
        name: "name",
        displayName: "Name",
        dataType: "SingleLine.Text",
        alias: "name",
        order: 0,
        visualSizeFactor: 1,
      },
      {
        name: "amount",
        displayName: "amount",
        dataType: "SingleLine.Text",
        alias: "amount",
        order: 1,
        visualSizeFactor: 1,
      },
    ]);
    expect([dataSet.getTargetEntityType(), dataSet.getViewId(), dataSet.getTitle()]).toEqual([
      "account",
      "view",
      "Accounts",
    ]);
    expect([dataSet.error, dataSet.errorMessage, dataSet.loading, dataSet.sorting]).toEqual([
      false,
      "",
      false,
      [],
    ]);
  });

  function record(id: string): ComponentFramework.PropertyHelper.DataSetApi.EntityRecord {
    const found = dataSet.records[id];
    if (found === undefined) {
      throw new TypeError(`Missing record ${id}.`);
    }
    return found;
  }

  it("reads cells and references", () => {
    const first = record("r1");
    expect(first.getRecordId()).toBe("r1");
    expect(first.getValue("name")).toBe("A");
    expect(first.getFormattedValue("amount")).toBe("5.00");
    expect(first.getFormattedValue("name")).toBe("A");
    expect(first.getNamedReference()).toEqual({
      id: { guid: "r1" },
      etn: "account",
      name: "Row A",
    });
    const second = record("r2");
    expect(second.getFormattedValue("missing")).toBe("");
    expect(second.getValue("missing")).toBe("");
    expect(second.getFormattedValue("tags")).toBe("[1,2]");
    expect(second.getFormattedValue("flag")).toBe("false");
    expect(second.getNamedReference().name).toBe("");
  });

  it("has defaults", () => {
    const empty = dataSetProperty();
    expect(empty.sortedRecordIds).toEqual([]);
    expect(empty.columns).toEqual([]);
    expect([empty.getTargetEntityType(), empty.getViewId(), empty.getTitle()]).toEqual([
      "",
      "",
      "",
    ]);
    expect(empty.loading).toBe(false);
    expect(dataSetProperty({ loading: true }).loading).toBe(true);
  });

  it("tracks the selection with copies", () => {
    expect(dataSet.getSelectedRecordIds()).toEqual([]);
    const ids = ["r1"];
    dataSet.setSelectedRecordIds(ids);
    ids.push("r2");
    expect(dataSet.getSelectedRecordIds()).toEqual(["r1"]);
    dataSet.getSelectedRecordIds().push("x");
    expect(dataSet.getSelectedRecordIds()).toEqual(["r1"]);
    dataSet.clearSelectedRecordIds();
    expect(dataSet.getSelectedRecordIds()).toEqual([]);
  });

  it("records refresh and opened items", () => {
    const fresh = dataSetProperty();
    fresh.refresh();
    fresh.refresh();
    expect(fresh.refreshCount).toBe(2);
    const reference = { id: { guid: "r1" }, name: "A" };
    fresh.openDatasetItem(reference);
    expect(fresh.openedItems).toEqual([reference]);
  });

  it("stores a filter and linked entities", () => {
    const fresh = dataSetProperty();
    expect(fresh.filtering.getFilter()).toEqual({ conditions: [], filterOperator: 0 });
    const filter = {
      conditions: [{ attributeName: "name", conditionOperator: 0 as const, value: "A" }],
      filterOperator: 1 as const,
    };
    fresh.filtering.setFilter(filter);
    expect(fresh.filtering.getFilter()).toBe(filter);
    fresh.filtering.clearFilter();
    expect(fresh.filtering.getFilter()).toEqual({ conditions: [], filterOperator: 0 });
    const link = { name: "contact", from: "a", to: "b", linkType: "inner", alias: "c" };
    fresh.linking.addLinkedEntity(link);
    expect(fresh.linking.getLinkedEntities()).toEqual([link]);
    fresh.linking.getLinkedEntities().length = 0;
    expect(fresh.linking.getLinkedEntities()).toHaveLength(1);
  });

  it("has one page with every row", () => {
    const { paging } = dataSet;
    expect(paging).toMatchObject({
      totalResultCount: 2,
      pageSize: 2,
      firstPageNumber: 1,
      lastPageNumber: 1,
      hasNextPage: false,
      hasPreviousPage: false,
    });
    paging.setPageSize(10);
    expect(paging.pageSize).toBe(10);
    expect(() => {
      paging.reset();
    }).not.toThrow();
    expect(() => {
      paging.loadNextPage();
    }).toThrow(new PcfFakeError("dataSet.paging.loadNextPage is not supported by the PCF fake."));
    expect(() => {
      paging.loadPreviousPage();
    }).toThrow("dataSet.paging.loadPreviousPage");
    expect(() => {
      paging.loadExactPage();
    }).toThrow("dataSet.paging.loadExactPage");
  });
});

describe("InputsBuilder", () => {
  it("builds every property type under its key", () => {
    const due = new Date("2026-01-01T00:00:00Z");
    const inputs = inputsFor<IInputs>()
      .singleLine("text", "abc")
      .wholeNumber("count", 3)
      .decimal("amount", 1.5)
      .twoOptions("enabled", true)
      .optionSet("status", 1)
      .dateTime("due", due)
      .lookup("owner", [{ id: "1", entityType: "systemuser" }])
      .dataSet("items", { rows: [{ id: "r", values: {} }] })
      .build();
    expect(inputs.text.raw).toBe("abc");
    expect(inputs.count.raw).toBe(3);
    expect(inputs.amount.raw).toBe(1.5);
    expect(inputs.enabled.raw).toBe(true);
    expect(inputs.status.raw).toBe(1);
    expect(inputs.due.raw).toBe(due);
    expect(inputs.owner.raw).toHaveLength(1);
    expect(inputs.items.sortedRecordIds).toEqual(["r"]);
  });

  it("tracks the changed keys in order of first change", () => {
    const builder = inputsFor<IInputs>().singleLine("text", "a").wholeNumber("count", 1);
    builder.singleLine("text", "b");
    expect(builder.changedKeys).toEqual(["text", "count"]);
    builder.changedKeys.length = 0;
    expect(builder.changedKeys).toEqual(["text", "count"]);
  });

  it("starts from initial values without marking them changed", () => {
    const initial = inputsFor<IInputs>().singleLine("text", "a").build();
    const builder = inputsFor<IInputs>(initial);
    expect(builder.changedKeys).toEqual([]);
    expect(builder.build()).toEqual(initial);
    expect(builder.build()).not.toBe(initial);
  });

  it("sets ready-made values", () => {
    const text = stringProperty("x");
    const builder = inputsFor<IInputs>().set("text", text);
    expect(builder.build().text).toBe(text);
    expect(builder.changedKeys).toEqual(["text"]);
  });

  it("only accepts keys of the matching property type", () => {
    const builder = inputsFor<IInputs>();
    // @ts-expect-error a whole number input is not a text input
    builder.singleLine("count", "x");
    // @ts-expect-error a text input is not a whole number input
    builder.wholeNumber("text", 1);
    // @ts-expect-error unknown property
    builder.singleLine("nope", "x");
    // @ts-expect-error the raw value must match the property type
    builder.singleLine("text", 5);
    expect(builder.changedKeys).toEqual(["count", "text", "nope"]);
  });
});

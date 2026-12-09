// SPDX-License-Identifier: MIT
import { createFormContext, type FakeFormContext, type FormSpec } from "../src/index.ts";

export const ACCOUNT_ID = "7d2b9f4e-1c3a-4e5f-9a8b-0c1d2e3f4a5b";
export const CONTACT_ID = "11111111-2222-3333-4444-555555555555";

/** A form with one column of every supported type. */
export function accountForm(overrides: Partial<FormSpec> = {}): FakeFormContext {
  return createFormContext({
    entityName: "account",
    id: ACCOUNT_ID,
    primaryAttribute: "name",
    attributes: {
      name: { type: "string", value: "Contoso", requiredLevel: "required" },
      description: { type: "memo", value: null },
      numberofemployees: { type: "integer", value: 10, min: 0, max: 1000 },
      exchangerate: { type: "decimal", value: 1.5, precision: 4 },
      latitude: { type: "double", value: null },
      revenue: { type: "money", value: 100 },
      donotemail: { type: "boolean", value: false },
      industrycode: {
        type: "optionset",
        value: 1,
        options: [
          { value: 1, text: "Accounting" },
          { value: 2, text: "Consulting" },
        ],
      },
      categories: {
        type: "multiselectoptionset",
        value: [1],
        options: [
          { value: 1, text: "Preferred" },
          { value: 2, text: "Standard" },
        ],
      },
      lastonholdtime: { type: "datetime", value: new Date("2026-01-01T00:00:00Z") },
      primarycontactid: {
        type: "lookup",
        value: [{ id: CONTACT_ID, entityType: "contact", name: "Yvonne" }],
        targets: ["contact"],
      },
    },
    controls: {
      header_name: { attribute: "name", label: "Account Name" },
      contacts: { type: "subgrid", entityName: "contact", label: "Contacts" },
    },
    tabs: {
      general: {
        label: "General",
        sections: {
          summary: { controls: ["name", "primarycontactid", "contacts"] },
          details: { label: "Details", controls: ["industrycode"] },
        },
      },
      notes: { visible: false, displayState: "collapsed" },
    },
    ...overrides,
  });
}

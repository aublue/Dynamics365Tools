// SPDX-License-Identifier: MIT
import { BufferingLogger } from "@d365tools/logging";
import type { Mock } from "vitest";
import { vi } from "vitest";
import type { IWebApiTransport, RawRecord, TableDescriptor, TransportPage } from "../src/index.ts";
import { RequestCounter, WebApiClient } from "../src/index.ts";

/** Hand-written sample of what the descriptor generator will emit. */
export interface Account {
  accountid: string;
  name: string | null;
  revenue: number | null;
  createdon: string | null;
  donotemail: boolean | null;
  primarycontactid: string | null;
}

export interface Contact {
  contactid: string;
  fullname: string | null;
  birthdate: string | null;
  parentcustomerid: string | null;
}

export const accountTable: TableDescriptor<Account> = {
  logicalName: "account",
  entitySetName: "accounts",
  fields: {
    accountid: { column: "accountid", kind: "guid" },
    name: { column: "name", kind: "string" },
    revenue: { column: "revenue", kind: "number" },
    createdon: { column: "createdon", kind: "date" },
    donotemail: { column: "donotemail", kind: "boolean" },
    primarycontactid: {
      column: "primarycontactid",
      kind: "lookup",
      navigation: "primarycontactid",
    },
  },
};

export const contactTable: TableDescriptor<Contact> = {
  logicalName: "contact",
  entitySetName: "contacts",
  fields: {
    contactid: { column: "contactid", kind: "guid" },
    fullname: { column: "fullname", kind: "string" },
    birthdate: { column: "birthdate", kind: "date" },
    parentcustomerid: {
      column: "parentcustomerid",
      kind: "lookup",
      navigation: "parentcustomerid_account",
    },
  },
};

export const ID = "0f8fad5b-d9cb-469f-a165-70867728950e";

/** A transport whose calls are Vitest mocks that resolve to the given values. */
export function scriptedTransport(
  pages: readonly TransportPage[] = [{ entities: [] }],
  record: RawRecord = {},
): { [K in keyof IWebApiTransport]: Mock<IWebApiTransport[K]> } {
  const queue = [...pages];
  return {
    createRecord: vi.fn(() => Promise.resolve({ id: ID })),
    retrieveRecord: vi.fn(() => Promise.resolve(record)),
    retrieveMultipleRecords: vi.fn(() => Promise.resolve(queue.shift() ?? { entities: [] })),
    updateRecord: vi.fn(() => Promise.resolve({})),
    deleteRecord: vi.fn(() => Promise.resolve("")),
  };
}

export function clientFor(transport: IWebApiTransport): {
  client: WebApiClient;
  logger: BufferingLogger;
  counter: RequestCounter;
} {
  const logger = new BufferingLogger();
  const counter = new RequestCounter();
  return { client: new WebApiClient(transport, logger, counter), logger, counter };
}

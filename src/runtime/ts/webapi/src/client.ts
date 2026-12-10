// SPDX-License-Identifier: MIT
import { D365Exception } from "@d365tools/errors";
import { Tokens } from "@d365tools/form-runtime";
import type { ILogger } from "@d365tools/logging";
import type { FieldName, TableDescriptor } from "./descriptor.ts";
import { invalidResponse } from "./invalid.ts";
import { normalizeGuid } from "./literals.ts";
import { detailsOf, mapError } from "./map-error.ts";
import { WebApiLogKeys } from "./messages.ts";
import type { IWebApiRequestObserver, WebApiOperation } from "./observer.ts";
import type { Expand, Query } from "./query.ts";
import { buildQuery } from "./query.ts";
import type { TableRecord } from "./result.ts";
import { FORMATTED_VALUES_PREFER, toRecord } from "./result.ts";
import type { IWebApiTransport, Thenable, TransportPage } from "./transport.ts";
import { WebApiTokens } from "./tokens.ts";
import type { WriteValues } from "./write.ts";
import { toBody } from "./write.ts";

/** Options of `retrieve`. */
export interface RetrieveOptions {
  readonly formattedValues?: boolean;
  readonly expand?: readonly Expand[];
}

/** The typed Web API client. All failures are `D365Exception`s with `webapi.*` keys. */
export interface IWebApiClient {
  /** Reads one record. `columns` is required and becomes `$select`. */
  retrieve<Row extends object, C extends FieldName<Row>>(
    table: TableDescriptor<Row>,
    id: string,
    columns: readonly C[],
    options?: RetrieveOptions,
  ): Promise<TableRecord<Row, C>>;
  /** Reads all matching records, following `@odata.nextLink`. */
  retrieveMultiple<Row extends object, C extends FieldName<Row>>(
    table: TableDescriptor<Row>,
    query: Query<Row, C>,
  ): Promise<TableRecord<Row, C>[]>;
  /** Reads page by page, so callers can stop early. */
  retrievePages<Row extends object, C extends FieldName<Row>>(
    table: TableDescriptor<Row>,
    query: Query<Row, C>,
  ): AsyncGenerator<TableRecord<Row, C>[]>;
  /** Creates a record and returns its id. */
  create<Row extends object>(
    table: TableDescriptor<Row>,
    values: WriteValues<Row>,
  ): Promise<string>;
  update<Row extends object>(
    table: TableDescriptor<Row>,
    id: string,
    values: WriteValues<Row>,
  ): Promise<void>;
  delete<Row extends object>(table: TableDescriptor<Row>, id: string): Promise<void>;
}

function nextOptions(page: TransportPage, current: string): string | undefined {
  if (page.nextLink === undefined || page.nextLink === "") {
    return undefined;
  }
  const query = /\?(.+)/s.exec(page.nextLink)?.[1];
  if (query === undefined || `?${query}` === current) {
    throw invalidResponse();
  }
  return `?${query}`;
}

export class WebApiClient implements IWebApiClient {
  static readonly inject = [
    WebApiTokens.Transport,
    Tokens.Logger,
    WebApiTokens.RequestObserver,
  ] as const;

  constructor(
    private readonly transport: IWebApiTransport,
    private readonly logger: ILogger,
    private readonly observer: IWebApiRequestObserver,
  ) {}

  async retrieve<Row extends object, C extends FieldName<Row>>(
    table: TableDescriptor<Row>,
    id: string,
    columns: readonly C[],
    options: RetrieveOptions = {},
  ): Promise<TableRecord<Row, C>> {
    const guid = normalizeGuid(id);
    const expand = options.expand ?? [];
    const query = buildQuery(table, { columns, expand });
    const prefer = options.formattedValues === true ? FORMATTED_VALUES_PREFER : undefined;
    const raw = await this.send("retrieve", table, () =>
      this.transport.retrieveRecord(table.logicalName, guid, query, prefer),
    );
    return toRecord(table, columns, raw, {
      formattedValues: options.formattedValues === true,
      expand,
    });
  }

  async retrieveMultiple<Row extends object, C extends FieldName<Row>>(
    table: TableDescriptor<Row>,
    query: Query<Row, C>,
  ): Promise<TableRecord<Row, C>[]> {
    const records: TableRecord<Row, C>[] = [];
    for await (const page of this.retrievePages(table, query)) {
      records.push(...page);
    }
    return records;
  }

  async *retrievePages<Row extends object, C extends FieldName<Row>>(
    table: TableDescriptor<Row>,
    query: Query<Row, C>,
  ): AsyncGenerator<TableRecord<Row, C>[]> {
    const prefer = query.formattedValues === true ? FORMATTED_VALUES_PREFER : undefined;
    const mapping = { formattedValues: query.formattedValues === true, expand: query.expand ?? [] };
    let options: string | undefined = buildQuery(table, query);
    while (options !== undefined) {
      const current: string = options;
      const page = await this.send("retrieveMultiple", table, () =>
        this.transport.retrieveMultipleRecords(
          table.logicalName,
          current,
          query.maxPageSize,
          prefer,
        ),
      );
      yield page.entities.map((raw) => toRecord(table, query.columns, raw, mapping));
      options = nextOptions(page, current);
    }
  }

  async create<Row extends object>(
    table: TableDescriptor<Row>,
    values: WriteValues<Row>,
  ): Promise<string> {
    const body = toBody(table, values);
    const created = await this.send("create", table, () =>
      this.transport.createRecord(table.logicalName, body),
    );
    return created.id;
  }

  async update<Row extends object>(
    table: TableDescriptor<Row>,
    id: string,
    values: WriteValues<Row>,
  ): Promise<void> {
    const guid = normalizeGuid(id);
    const body = toBody(table, values);
    await this.send("update", table, () =>
      this.transport.updateRecord(table.logicalName, guid, body),
    );
  }

  async delete<Row extends object>(table: TableDescriptor<Row>, id: string): Promise<void> {
    const guid = normalizeGuid(id);
    await this.send("delete", table, () => this.transport.deleteRecord(table.logicalName, guid));
  }

  private async send<T, Row extends object>(
    operation: WebApiOperation,
    table: TableDescriptor<Row>,
    call: () => Thenable<T>,
  ): Promise<T> {
    this.observer.onRequest({ operation, table: table.logicalName });
    try {
      return await call();
    } catch (cause) {
      const details = detailsOf(cause);
      const error = mapError(details, table.logicalName);
      this.logger.error(WebApiLogKeys.requestFailed, {
        operation,
        table: table.logicalName,
        key: error.key,
        ...details,
      });
      throw new D365Exception(error, cause);
    }
  }
}

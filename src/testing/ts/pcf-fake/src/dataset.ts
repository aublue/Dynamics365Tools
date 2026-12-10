// SPDX-License-Identifier: MIT
import { unsupported } from "./errors.ts";

type CellValue = ReturnType<ComponentFramework.PropertyHelper.DataSetApi.EntityRecord["getValue"]>;

/** One row of a fake data set: its id, entity type and cell values by column name. */
export interface DataSetRow {
  readonly id: string;
  readonly values: Readonly<Record<string, CellValue>>;
  /** Display texts by column name; a column without one shows its value as text. */
  readonly formatted?: Readonly<Record<string, string>>;
  readonly name?: string;
}

/** A column of a fake data set; everything but the name has a default. */
export interface DataSetColumnSpec {
  readonly name: string;
  readonly displayName?: string;
  readonly dataType?: string;
}

/** Options of {@link dataSetProperty}. */
export interface DataSetOptions {
  readonly rows?: readonly DataSetRow[];
  readonly columns?: readonly DataSetColumnSpec[];
  readonly targetEntityType?: string;
  readonly viewId?: string;
  readonly title?: string;
  readonly loading?: boolean;
}

function asText(cell: CellValue | undefined): string {
  if (cell === undefined) {
    return "";
  }
  return typeof cell === "object" ? JSON.stringify(cell) : String(cell);
}

class FakeEntityRecord implements ComponentFramework.PropertyHelper.DataSetApi.EntityRecord {
  public constructor(
    private readonly row: DataSetRow,
    private readonly entityType: string,
  ) {}

  public getRecordId(): string {
    return this.row.id;
  }

  public getValue(columnName: string): CellValue {
    return this.row.values[columnName] ?? "";
  }

  public getFormattedValue(columnName: string): string {
    return this.row.formatted?.[columnName] ?? asText(this.row.values[columnName]);
  }

  public getNamedReference(): ComponentFramework.EntityReference {
    return { id: { guid: this.row.id }, etn: this.entityType, name: this.row.name ?? "" };
  }
}

class FakeFiltering implements ComponentFramework.PropertyHelper.DataSetApi.Filtering {
  private filter: ComponentFramework.PropertyHelper.DataSetApi.FilterExpression = {
    conditions: [],
    filterOperator: 0,
  };

  public getFilter(): ComponentFramework.PropertyHelper.DataSetApi.FilterExpression {
    return this.filter;
  }

  public setFilter(
    expression: ComponentFramework.PropertyHelper.DataSetApi.FilterExpression,
  ): void {
    this.filter = expression;
  }

  public clearFilter(): void {
    this.filter = { conditions: [], filterOperator: 0 };
  }
}

class FakeLinking implements ComponentFramework.PropertyHelper.DataSetApi.Linking {
  private readonly entities: ComponentFramework.PropertyHelper.DataSetApi.LinkEntityExposedExpression[] =
    [];

  public getLinkedEntities(): ComponentFramework.PropertyHelper.DataSetApi.LinkEntityExposedExpression[] {
    return [...this.entities];
  }

  public addLinkedEntity(
    expression: ComponentFramework.PropertyHelper.DataSetApi.LinkEntityExposedExpression,
  ): void {
    this.entities.push(expression);
  }
}

/** A single page that holds every row; moving between pages is not supported. */
class FakePaging implements ComponentFramework.PropertyHelper.DataSetApi.Paging {
  public readonly firstPageNumber = 1;
  public readonly lastPageNumber = 1;
  public readonly hasNextPage = false;
  public readonly hasPreviousPage = false;

  public constructor(
    public readonly totalResultCount: number,
    public pageSize: number,
  ) {}

  public loadNextPage(): void {
    unsupported("dataSet.paging.loadNextPage");
  }

  public loadPreviousPage(): void {
    unsupported("dataSet.paging.loadPreviousPage");
  }

  public loadExactPage(): void {
    unsupported("dataSet.paging.loadExactPage");
  }

  public reset(): void {
    // A single page has nothing to reset.
  }

  public setPageSize(pageSize: number): void {
    this.pageSize = pageSize;
  }
}

/**
 * Minimal data set property: records, columns, selection, a stored filter, linked entities and a
 * single page. `refresh` and `openDatasetItem` are recorded for assertions.
 */
export class FakeDataSet implements ComponentFramework.PropertyTypes.DataSet {
  public readonly columns: ComponentFramework.PropertyHelper.DataSetApi.Column[];
  public readonly records: Record<
    string,
    ComponentFramework.PropertyHelper.DataSetApi.EntityRecord
  >;
  public readonly sortedRecordIds: string[];
  public readonly sorting: ComponentFramework.PropertyHelper.DataSetApi.SortStatus[] = [];
  public readonly filtering = new FakeFiltering();
  public readonly linking = new FakeLinking();
  public readonly paging: FakePaging;
  public error = false;
  public errorMessage = "";
  public loading: boolean;
  /** Number of `refresh` calls so far. */
  public refreshCount = 0;
  /** References passed to `openDatasetItem`, in order. */
  public readonly openedItems: ComponentFramework.EntityReference[] = [];
  private selected: string[] = [];
  private readonly entityType: string;
  private readonly viewId: string;
  private readonly title: string;

  public constructor(options: DataSetOptions = {}) {
    const rows = options.rows ?? [];
    this.entityType = options.targetEntityType ?? "";
    this.viewId = options.viewId ?? "";
    this.title = options.title ?? "";
    this.loading = options.loading ?? false;
    this.columns = (options.columns ?? []).map((column, order) => ({
      name: column.name,
      displayName: column.displayName ?? column.name,
      dataType: column.dataType ?? "SingleLine.Text",
      alias: column.name,
      order,
      visualSizeFactor: 1,
    }));
    this.records = Object.fromEntries(
      rows.map((row) => [row.id, new FakeEntityRecord(row, this.entityType)]),
    );
    this.sortedRecordIds = rows.map((row) => row.id);
    this.paging = new FakePaging(rows.length, rows.length);
  }

  public getSelectedRecordIds(): string[] {
    return [...this.selected];
  }

  public setSelectedRecordIds(ids: string[]): void {
    this.selected = [...ids];
  }

  public clearSelectedRecordIds(): void {
    this.selected = [];
  }

  public getTargetEntityType(): string {
    return this.entityType;
  }

  public getViewId(): string {
    return this.viewId;
  }

  public getTitle(): string {
    return this.title;
  }

  public refresh(): void {
    this.refreshCount += 1;
  }

  public openDatasetItem(entityReference: ComponentFramework.EntityReference): void {
    this.openedItems.push(entityReference);
  }
}

/** Creates a data set parameter for a control input of type `DataSet`. */
export function dataSetProperty(options: DataSetOptions = {}): FakeDataSet {
  return new FakeDataSet(options);
}

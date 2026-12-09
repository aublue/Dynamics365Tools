// SPDX-License-Identifier: MIT

type Selector<T> = string | number | Xrm.Collection.MatchingDelegate<T> | undefined;

/** Key selector for items addressed by `getName()`. */
export const byName = (item: { getName(): string }): string => item.getName();

/** Key selector for items addressed by `getId()`. */
export const byId = (item: { getId(): string }): string => item.getId();

/** Key selector for grid rows, addressed by the id of the row's record. */
export const byRowId = (row: Xrm.Controls.Grid.GridRow): string => row.data.entity.getId();

/** Ordered, name-addressable collection with the semantics of the client API's item collections. */
export class FakeItemCollection<T> implements Xrm.Collection.ItemCollection<T> {
  private readonly items: T[] = [];

  public constructor(
    private readonly keyOf: (item: T) => string,
    items: Iterable<T> = [],
  ) {
    this.items.push(...items);
  }

  public add(item: T): void {
    this.items.push(item);
  }

  public forEach(delegate: Xrm.Collection.IterativeDelegate<T>): void {
    this.items.forEach((item, index) => {
      delegate(item, index);
    });
  }

  public get(itemNameOrNumber: string | number): T | null;
  // eslint-disable-next-line @typescript-eslint/no-unnecessary-type-parameters -- mirrors the client API declaration
  public get<TSubType extends T>(itemNameOrNumber: string | number): TSubType;
  public get(delegate?: Xrm.Collection.MatchingDelegate<T>): T[];
  public get(selector?: Selector<T>): T | T[] | null {
    return this.find(selector);
  }

  /** Non-overloaded form of {@link get}, used by the fake's own lookups. */
  public find(selector: Selector<T>): T | T[] | null {
    if (selector === undefined) {
      return [...this.items];
    }
    if (typeof selector === "function") {
      return this.items.filter((item, index) => selector(item, index));
    }
    if (typeof selector === "number") {
      return this.items[selector] ?? null;
    }
    return this.items.find((item) => this.keyOf(item) === selector) ?? null;
  }

  public getLength(): number {
    return this.items.length;
  }

  public toArray(): readonly T[] {
    return [...this.items];
  }
}

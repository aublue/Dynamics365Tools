// SPDX-License-Identifier: MIT
import { describe, expect, it, vi } from "vitest";
import { FakeItemCollection, XrmFakePromise } from "../src/index.ts";
import { byRowId } from "../src/collection.ts";
import { HandlerList } from "../src/events.ts";

describe("XrmFakePromise", () => {
  it("is awaitable and chains with then", async () => {
    const doubled = XrmFakePromise.resolve(2).then((value) => value * 2);

    expect(await doubled).toBe(4);
  });

  it("handles rejections with then, catch and fail", async () => {
    const failure = new Error("boom");

    expect(await XrmFakePromise.reject(failure).then(undefined, (reason) => reason)).toBe(failure);
    expect(
      await XrmFakePromise.reject(failure).catch((reason: unknown) => (reason as Error).message),
    ).toBe("boom");
    expect(await XrmFakePromise.reject(failure).fail((reason) => reason.message)).toBe("boom");
  });

  it("runs finally and always callbacks on both outcomes", async () => {
    const finallyCallback = vi.fn();
    const alwaysCallback = vi.fn(() => "always");

    expect(await XrmFakePromise.resolve(1).finally(finallyCallback)).toBe(1);
    await expect(XrmFakePromise.reject(new Error("x")).finally(finallyCallback)).rejects.toThrow(
      "x",
    );
    expect(await XrmFakePromise.resolve(1).always(alwaysCallback)).toBe("always");
    expect(await XrmFakePromise.reject(new Error("x")).always(alwaysCallback)).toBe("always");
    expect(finallyCallback).toHaveBeenCalledTimes(2);
    expect(alwaysCallback).toHaveBeenCalledTimes(2);
  });

  it("wraps native promises", async () => {
    expect(await XrmFakePromise.from(Promise.resolve("native"))).toBe("native");
  });
});

describe("FakeItemCollection", () => {
  const collection = (): FakeItemCollection<{ name: string }> =>
    new FakeItemCollection((item) => item.name, [{ name: "a" }, { name: "b" }]);

  it("gets items by name, index and predicate", () => {
    const items = collection();

    expect(items.get("b")).toEqual({ name: "b" });
    expect(items.get(0)).toEqual({ name: "a" });
    expect(items.get(5)).toBeNull();
    expect(items.get("z")).toBeNull();
    expect(items.get((item, index) => item.name === "b" && index === 1)).toEqual([{ name: "b" }]);
    expect(items.get()).toEqual([{ name: "a" }, { name: "b" }]);
    expect(items.getLength()).toBe(2);
  });

  it("iterates with index and returns copies of the item list", () => {
    const items = collection();
    const seen: unknown[] = [];
    items.forEach((item, index) => seen.push(`${item.name}${String(index)}`));
    items.add({ name: "c" });
    (items.toArray() as { name: string }[]).pop();

    expect(seen).toEqual(["a0", "b1"]);
    expect(items.getLength()).toBe(3);
  });
});

describe("HandlerList", () => {
  it("keeps a single entry per handler and preserves order", () => {
    const list = new HandlerList<() => void>();
    const a = (): void => undefined;
    const b = (): void => undefined;
    list.add(a);
    list.add(b);
    list.add(a);

    expect(list.snapshot()).toEqual([a, b]);
  });

  it("ignores removal of handlers that were never added", () => {
    const list = new HandlerList<() => void>();
    const a = (): void => undefined;
    const b = (): void => undefined;
    list.add(a);
    list.add(b);
    list.remove(() => undefined);
    list.remove(a);

    expect(list.snapshot()).toEqual([b]);
  });
});

describe("byRowId", () => {
  it("addresses grid rows by the id of their record", () => {
    const row = {
      data: { entity: { getId: () => "{ID}" } },
    } as unknown as Xrm.Controls.Grid.GridRow;

    expect(byRowId(row)).toBe("{ID}");
    expect(new FakeItemCollection(byRowId, [row]).get("{ID}")).toBe(row);
  });
});

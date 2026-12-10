// SPDX-License-Identifier: MIT
import { describe, expect, it } from "vitest";
import { afterwards, guard, isThenable, runSequential } from "../src/sequence.ts";
import { later } from "./fixtures.ts";

describe("isThenable", () => {
  it("recognizes promises and promise-like objects only", () => {
    expect(isThenable(Promise.resolve())).toBe(true);
    expect(isThenable({ then: () => undefined })).toBe(true);
    expect(isThenable({ then: 1 })).toBe(false);
    expect(isThenable({})).toBe(false);
    expect(isThenable(null)).toBe(false);
    expect(isThenable(undefined)).toBe(false);
    expect(isThenable("then")).toBe(false);
    expect(isThenable(Object.assign(() => undefined, { then: () => undefined }))).toBe(false);
  });
});

describe("afterwards", () => {
  it("calls back at once for a plain value and returns it", () => {
    const calls: string[] = [];

    expect(afterwards(7, () => calls.push("done"))).toBe(7);
    expect(calls).toEqual(["done"]);
  });

  it("calls back after a promise settles and returns the chained promise", async () => {
    const calls: string[] = [];

    const result = afterwards(later(1), () => calls.push("done"));

    expect(calls).toEqual([]);
    expect(isThenable(result)).toBe(true);
    await result;
    expect(calls).toEqual(["done"]);
  });
});

describe("guard", () => {
  it("returns the result of a synchronous function", () => {
    const errors: unknown[] = [];

    expect(
      guard(
        () => 7,
        (error) => errors.push(error),
      ),
    ).toBe(7);
    expect(errors).toEqual([]);
  });

  it("reports a thrown error and returns undefined", () => {
    const errors: unknown[] = [];
    const boom = new Error("boom");

    const result = guard(
      () => {
        throw boom;
      },
      (error) => errors.push(error),
    );

    expect(result).toBeUndefined();
    expect(errors).toEqual([boom]);
  });

  it("returns a promise that resolves with the value or reports the rejection", async () => {
    const errors: unknown[] = [];
    const boom = new Error("boom");

    await expect(
      guard(
        () => later(7),
        (error) => errors.push(error),
      ),
    ).resolves.toBe(7);
    expect(errors).toEqual([]);

    const thenable = {
      then: (_: unknown, reject: (reason: unknown) => void) => {
        reject(boom);
      },
    };
    await guard(
      () => thenable,
      (error) => errors.push(error),
    );
    expect(errors).toEqual([boom]);
  });
});

describe("runSequential", () => {
  it("runs synchronous steps synchronously and returns nothing", () => {
    const seen: number[] = [];

    const result = runSequential([() => seen.push(1), () => seen.push(2), () => seen.push(3)]);

    expect(result).toBeUndefined();
    expect(seen).toEqual([1, 2, 3]);
    expect(runSequential([])).toBeUndefined();
  });

  it("awaits asynchronous steps before the following ones", async () => {
    const seen: string[] = [];
    const slow = (name: string) => async (): Promise<void> => {
      await later(undefined);
      seen.push(name);
    };

    const result = runSequential([
      () => seen.push("a"),
      slow("b"),
      () => seen.push("c"),
      slow("d"),
      () => seen.push("e"),
    ]);

    expect(seen).toEqual(["a"]);
    expect(result).toBeInstanceOf(Promise);
    await result;
    expect(seen).toEqual(["a", "b", "c", "d", "e"]);
  });
});

// SPDX-License-Identifier: MIT
/* eslint-disable @typescript-eslint/no-extraneous-class -- marker classes are the subject of these tests */
import { describe, expect, it } from "vitest";
import {
  createContainer,
  createToken,
  resolveAll,
  topologicalOrder,
  type DiError,
} from "../src/index.ts";

const Log = createToken<string>("Log");

class A {}
class B {
  static runsAfter = [A];
}
class C {
  static inject = [B] as const;
  constructor(readonly b: B) {}
}
class D {
  static inject = [Log] as const;
  constructor(readonly log: string) {}
}
class External {}
class E {
  static runsAfter = [External];
}

describe("topologicalOrder", () => {
  it("keeps declared order without constraints", () => {
    expect(topologicalOrder([D, A])).toEqual([D, A]);
  });

  it("puts predecessors first via inject and runsAfter", () => {
    expect(topologicalOrder([C, B, A])).toEqual([A, B, C]);
    expect(topologicalOrder([B, D, A])).toEqual([A, B, D]);
  });

  it("ignores predecessors outside the list and accepts a custom accessor", () => {
    expect(topologicalOrder([E, A])).toEqual([E, A]);
    expect(topologicalOrder([A, D], (c) => (c === A ? [D] : undefined))).toEqual([D, A]);
  });

  it("reports cycles with the full path", () => {
    try {
      topologicalOrder([A, B, D], (c) => (c === A ? [B] : c === B ? [A] : undefined));
      expect.unreachable();
    } catch (e) {
      const err = e as DiError;
      expect(err.key).toBe("di.cycle");
      expect(err.params).toEqual({ path: ["A", "B", "A"] });
    }
  });
});

describe("topologicalOrder paths", () => {
  class P {}
  class Q {}
  class R {}

  it("reports only the cycle itself, not siblings visited before it", () => {
    const after = (c: unknown): readonly (typeof P)[] | undefined =>
      c === P ? [Q] : c === Q ? [R] : c === R ? [Q] : undefined;
    try {
      topologicalOrder([P, Q, R], after);
      expect.unreachable();
    } catch (e) {
      expect((e as DiError).params).toEqual({ path: ["Q", "R", "Q"] });
    }
  });

  it("does not keep finished classes on the cycle path", () => {
    const after = (c: unknown): readonly (typeof P)[] | undefined =>
      c === P ? [Q, R] : c === R ? [P] : undefined;
    try {
      topologicalOrder([P, Q, R], after);
      expect.unreachable();
    } catch (e) {
      expect((e as DiError).params).toEqual({ path: ["P", "R", "P"] });
    }
  });

  it("ignores injected tokens", () => {
    expect(topologicalOrder([D])).toEqual([D]);
  });
});

describe("resolveAll", () => {
  it("resolves in dependency order and registers unknown classes", () => {
    const c = createContainer().useValue(Log, "l");
    const result = resolveAll(c, [C, B, A, D]);
    expect(result.map((x) => x.constructor)).toEqual([A, B, C, D]);
    expect((result[2] as C).b).toBe(result[1]);
  });

  it("keeps existing registrations", () => {
    const custom = new A();
    const c = createContainer().useValue(A, custom);
    expect(resolveAll(c, [A])[0]).toBe(custom);
  });
});

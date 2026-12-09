// SPDX-License-Identifier: MIT
/* eslint-disable @typescript-eslint/no-extraneous-class -- marker classes are the subject of these tests */
import { describe, expect, it } from "vitest";
import { createContainer, createToken, DiError } from "../src/index.ts";

interface ILog {
  log(m: string): void;
}
const Log = createToken<ILog>("Log");
const Name = createToken<string>("Name");

class Greeter {
  static inject = [Log, Name] as const;
  constructor(
    readonly log: ILog,
    readonly name: string,
  ) {}
}

function setup() {
  return createContainer()
    .useValue(Log, { log: () => undefined })
    .useValue(Name, "x");
}

describe("container", () => {
  it("resolves values, classes and factories", () => {
    const c = setup().useClass(Greeter, Greeter);
    const g = c.resolve(Greeter);
    expect(g.name).toBe("x");
    const Upper = createToken<string>("Upper");
    c.useFactory(Upper, (r) => r.resolve(Greeter).name.toUpperCase());
    expect(c.resolve(Upper)).toBe("X");
  });

  it("caches singletons and recreates transients", () => {
    const c = setup().useClass(Greeter, Greeter);
    expect(c.resolve(Greeter)).toBe(c.resolve(Greeter));
    const t = setup().useClass(Greeter, Greeter, "transient");
    expect(t.resolve(Greeter)).not.toBe(t.resolve(Greeter));
  });

  it("drops the cached singleton when re-registered", () => {
    const c = createContainer().useValue(Name, "a");
    const T = createToken<object>("T");
    c.useFactory(T, () => ({}));
    const first = c.resolve(T);
    c.useFactory(T, () => ({}));
    expect(c.resolve(T)).not.toBe(first);
  });

  it("shares parent singletons with scopes and keeps scope registrations local", () => {
    const root = setup().useClass(Greeter, Greeter);
    const scope = root.createScope().useValue(Name, "scoped");
    expect(scope.resolve(Greeter)).toBe(root.resolve(Greeter));
    expect(scope.resolve(Greeter).name).toBe("x");
    expect(scope.resolve(Name)).toBe("scoped");
    expect(root.resolve(Name)).toBe("x");
    expect(scope.has(Log)).toBe(true);
    expect(root.has(Greeter)).toBe(true);
    expect(createContainer().has(Log)).toBe(false);
  });

  it("builds transients from the parent in the requesting scope", () => {
    const root = setup().useClass(Greeter, Greeter, "transient");
    const scope = root.createScope().useValue(Name, "scoped");
    expect(scope.resolve(Greeter).name).toBe("scoped");
    expect(root.resolve(Greeter).name).toBe("x");
  });

  it("keeps singletons per scope when registered in the scope", () => {
    const root = setup();
    const a = root.createScope().useClass(Greeter, Greeter);
    const b = root.createScope().useClass(Greeter, Greeter);
    expect(a.resolve(Greeter)).not.toBe(b.resolve(Greeter));
  });

  it("reports missing registrations with key and path", () => {
    const c = createContainer().useClass(Greeter, Greeter);
    try {
      c.resolve(Greeter);
      expect.unreachable();
    } catch (e) {
      expect(e).toBeInstanceOf(DiError);
      const err = e as DiError;
      expect(err.name).toBe("DiError");
      expect(err.key).toBe("di.missingRegistration");
      expect(err.params).toEqual({ token: "Log", path: ["Greeter"] });
      expect(err.message).toBe("No registration for Log (required by: Greeter)");
    }
    expect(() => createContainer().resolve(Log)).toThrow(
      "No registration for Log (required by: root)",
    );
  });

  it("lists the whole resolution path of a missing registration", () => {
    const A = createToken<number>("A");
    const B = createToken<unknown>("B");
    const c = createContainer()
      .useFactory(A, (r) => r.resolve(B) as number)
      .useFactory(B, (r) => r.resolve(Log));
    expect(() => c.resolve(A)).toThrow("No registration for Log (required by: A -> B)");
  });

  it("detects cycles and reports the full path", () => {
    const A = createToken<number>("A");
    const B = createToken<number>("B");
    const C = createToken<number>("C");
    const c = createContainer()
      .useFactory(A, (r) => r.resolve(B))
      .useFactory(B, (r) => r.resolve(C))
      .useFactory(C, (r) => r.resolve(B));
    try {
      c.resolve(A);
      expect.unreachable();
    } catch (e) {
      const err = e as DiError;
      expect(err.key).toBe("di.cycle");
      expect(err.params).toEqual({ path: ["B", "C", "B"] });
      expect(err.message).toBe("Dependency cycle: B -> C -> B");
    }
  });

  it("names anonymous keys", () => {
    const anon = class {};
    Object.defineProperty(anon, "name", { value: "" });
    expect(() => createContainer().resolve(anon)).toThrow(/anonymous/);
    expect(() => createContainer().resolve(Symbol() as never)).toThrow(/token/);
  });

  it("creates distinct tokens per call", () => {
    expect(createToken<number>("a")).not.toBe(createToken<number>("a"));
  });
});

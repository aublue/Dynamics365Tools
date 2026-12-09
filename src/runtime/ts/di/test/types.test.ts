// SPDX-License-Identifier: MIT
/* eslint-disable @typescript-eslint/no-extraneous-class -- marker classes are the subject of these tests */
import { describe, expectTypeOf, it } from "vitest";
import { createContainer, createToken } from "../src/index.ts";
import type { Injectable, Token, Values } from "../src/index.ts";

interface ILog {
  log(m: string): void;
}
const Log = createToken<ILog>("Log");
const Num = createToken<number>("Num");
const Str = createToken<string>("Str");

class Ok {
  static inject = [Log, Num] as const;
  constructor(
    readonly l: ILog,
    readonly n: number,
  ) {}
}
class WrongOrder {
  static inject = [Num, Log] as const;
  constructor(
    readonly l: ILog,
    readonly n: number,
  ) {}
}
class TooFew {
  static inject = [Log] as const;
  constructor(
    readonly l: ILog,
    readonly n: number,
  ) {}
}
class TooMany {
  static inject = [Log, Num] as const;
  constructor(readonly l: ILog) {}
}
class WrongType {
  static inject = [Log, Str] as const;
  constructor(
    readonly l: ILog,
    readonly n: number,
  ) {}
}
class NoInject {}
class NoInjectButParams {
  constructor(readonly n: number) {}
}
class Dependent {
  static inject = [Ok] as const;
  constructor(readonly ok: Ok) {}
}

describe("type checks", () => {
  it("accepts matching inject lists", () => {
    const c = createContainer();
    c.useValue(Log, { log: () => undefined }).useValue(Num, 1);
    c.useClass(Ok, Ok);
    c.useClass(NoInject, NoInject);
    c.useClass(Dependent, Dependent);
    expectTypeOf(c.resolve(Log)).toEqualTypeOf<ILog>();
    expectTypeOf(c.resolve(Ok)).toEqualTypeOf<Ok>();
    expectTypeOf<Values<typeof Ok.inject>>().toEqualTypeOf<[ILog, number]>();
    expectTypeOf(Num).toEqualTypeOf<Token<number>>();
  });

  it("rejects mismatching inject lists at compile time", () => {
    const c = createContainer();
    // @ts-expect-error wrong order
    c.useClass(WrongOrder, WrongOrder);
    // @ts-expect-error too few tokens
    c.useClass(TooFew, TooFew);
    // @ts-expect-error too many tokens
    c.useClass(TooMany, TooMany);
    // @ts-expect-error wrong token type
    c.useClass(WrongType, WrongType);
    // @ts-expect-error constructor needs parameters but no inject list exists
    c.useClass(NoInjectButParams, NoInjectButParams);
    expectTypeOf<Injectable<typeof WrongOrder>>().toBeNever();
  });

  it("checks registered value types", () => {
    const c = createContainer();
    // @ts-expect-error value does not match token type
    c.useValue(Num, "text");
    // @ts-expect-error class does not produce the token type
    c.useClass(Log, Ok);
  });
});

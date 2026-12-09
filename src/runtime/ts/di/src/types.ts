// SPDX-License-Identifier: MIT
declare const brand: unique symbol;

/** Typed dependency key. At runtime a plain symbol; `T` exists only at compile time. */
export type Token<T> = symbol & { readonly [brand]: T };

/** Any constructor. `never[]` parameters accept every constructor signature. */
export type Class<T> = new (...args: never[]) => T;

/** Something a container can register and resolve: a token or a class. */
export type Key<T> = Token<T> | Class<T>;

/** One entry of a `static inject` list. */
export type Dep = Token<unknown> | Class<unknown>;

/** Maps an inject list to the tuple of values it provides. */
export type Values<Ts extends readonly Dep[]> = {
  -readonly [K in keyof Ts]: Ts[K] extends Token<infer T>
    ? T
    : Ts[K] extends Class<infer I>
      ? I
      : never;
};

/**
 * Resolves to `C` when its `static inject` list matches the constructor
 * parameters (count, order and types), otherwise to `never`.
 */
export type Injectable<C extends Class<unknown>> = C extends {
  readonly inject: infer D extends readonly Dep[];
}
  ? Values<D> extends ConstructorParameters<C>
    ? C
    : never
  : [] extends ConstructorParameters<C>
    ? C
    : never;

export type Lifetime = "singleton" | "transient";

/** Minimal view of a container handed to factories. */
export interface Resolver {
  resolve<T>(key: Key<T>): T;
}

export interface Container extends Resolver {
  /** Registers a class; its `static inject` list is type-checked against the constructor. */
  useClass<T, C extends Class<T>>(
    key: Key<T>,
    cls: C & Injectable<C>,
    lifetime?: Lifetime,
  ): Container;
  useValue<T>(key: Key<T>, value: T): Container;
  useFactory<T>(key: Key<T>, factory: (resolver: Resolver) => T, lifetime?: Lifetime): Container;
  /** True when the key is registered here or in a parent. */
  has(key: Key<unknown>): boolean;
  /** Child container. Inherits registrations; its own registrations stay local. */
  createScope(): Container;
}

// SPDX-License-Identifier: MIT
import { cycleError, missingRegistrationError } from "./errors.ts";
import { keyName } from "./token.ts";
import type { Class, Container, Dep, Key, Lifetime, Resolver } from "./types.ts";

type AnyKey = Key<unknown>;

interface Entry {
  readonly make: (resolver: Resolver) => unknown;
  readonly singleton: boolean;
}

interface Scope {
  readonly entries: Map<AnyKey, Entry>;
  readonly cache: Map<AnyKey, unknown>;
  readonly parent: Scope | undefined;
}

function lookup(scope: Scope, key: AnyKey): { entry: Entry; owner: Scope } | undefined {
  for (let s: Scope | undefined = scope; s; s = s.parent) {
    const entry = s.entries.get(key);
    if (entry) return { entry, owner: s };
  }
  return undefined;
}

function build(entry: Entry, scope: Scope, path: readonly AnyKey[]): unknown {
  return entry.make({ resolve: (key) => resolveIn(scope, key, path) as never });
}

function resolveIn(scope: Scope, key: AnyKey, path: readonly AnyKey[]): unknown {
  const names = (keys: readonly AnyKey[]): string[] => keys.map(keyName);
  if (path.includes(key)) throw cycleError(names([...path.slice(path.indexOf(key)), key]));
  const found = lookup(scope, key);
  if (!found) throw missingRegistrationError(keyName(key), names(path));
  const next = [...path, key];
  // Transients are built in the requesting scope, singletons in the owning one.
  if (!found.entry.singleton) return build(found.entry, scope, next);
  if (!found.owner.cache.has(key)) {
    found.owner.cache.set(key, build(found.entry, found.owner, next));
  }
  return found.owner.cache.get(key);
}

function instantiate(cls: Class<unknown>, resolver: Resolver): unknown {
  const deps = (cls as { inject?: readonly Dep[] }).inject ?? [];
  return new (cls as new (...args: unknown[]) => unknown)(...deps.map((d) => resolver.resolve(d)));
}

function wrap(scope: Scope): Container {
  const add = (key: AnyKey, make: Entry["make"], lifetime: Lifetime = "singleton"): Container => {
    scope.entries.set(key, { make, singleton: lifetime === "singleton" });
    scope.cache.delete(key);
    return self;
  };
  const self: Container = {
    resolve: (key) => resolveIn(scope, key, []) as never,
    useClass: (key, cls, lifetime) => add(key, (r) => instantiate(cls, r), lifetime),
    useValue: (key, value) => add(key, () => value),
    useFactory: (key, factory, lifetime) => add(key, factory, lifetime),
    has: (key) => lookup(scope, key) !== undefined,
    createScope: () => wrap({ entries: new Map(), cache: new Map(), parent: scope }),
  };
  return self;
}

/** Creates a root container. */
export function createContainer(): Container {
  return wrap({ entries: new Map(), cache: new Map(), parent: undefined });
}

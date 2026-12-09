// SPDX-License-Identifier: MIT

/** Thrown when a test uses the fake in a way the fake cannot (or the real client API would not) support. */
export class XrmFakeError extends Error {
  public override readonly name = "XrmFakeError";
}

/** Throws a uniform error for a client API member the fake does not implement. */
export function unsupported(member: string): never {
  throw new XrmFakeError(`${member} is not supported by @d365tools/xrm-fake.`);
}

/**
 * Wraps a partial implementation so that every member missing from it throws a clear
 * {@link XrmFakeError} when called, instead of failing with "x is not a function".
 */
export function partialFake<T extends object>(scope: string, implemented: Partial<T>): T {
  return new Proxy(implemented, {
    get(target, property, receiver) {
      if (typeof property === "symbol" || property in target || property === "then") {
        return Reflect.get(target, property, receiver) as unknown;
      }
      return () => unsupported(`${scope}.${property}`);
    },
  }) as T;
}

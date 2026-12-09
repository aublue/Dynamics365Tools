// SPDX-License-Identifier: MIT

export function isThenable(value: unknown): value is PromiseLike<unknown> {
  return (
    typeof value === "object" &&
    value !== null &&
    typeof (value as { then?: unknown }).then === "function"
  );
}

/**
 * Runs `run` and reports a thrown error or a rejection to `onError`. Stays synchronous unless
 * `run` returns a promise; the returned promise never rejects.
 */
export function guard(run: () => unknown, onError: (error: unknown) => void): unknown {
  try {
    const result = run();
    return isThenable(result) ? Promise.resolve(result).then(undefined, onError) : result;
  } catch (error: unknown) {
    onError(error);
    return undefined;
  }
}

/** Calls `then` once `value` is done: at once, or after the promise settles. Returns `value` or the chained promise. */
export function afterwards(value: unknown, then: () => void): unknown {
  if (isThenable(value)) {
    return Promise.resolve(value).then(then);
  }
  then();
  return value;
}

/**
 * Runs the steps one after another. A step that returns a promise is awaited before the next one
 * starts. As long as no step is asynchronous everything happens synchronously, which events such
 * as PreSearch require; only otherwise a promise is returned.
 */
export function runSequential(steps: readonly (() => unknown)[], from = 0): unknown {
  for (let index = from; index < steps.length; index += 1) {
    const result = (steps[index] as () => unknown)();
    if (isThenable(result)) {
      return Promise.resolve(result).then(() => runSequential(steps, index + 1));
    }
  }
  return undefined;
}

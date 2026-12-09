// SPDX-License-Identifier: MIT

type Fulfilled<T, U> = (value: T) => U | PromiseLike<U>;
type Rejected<U> = (reason: Xrm.ErrorResponse) => U | PromiseLike<U>;

/**
 * Promise returned by the fake client API. It is awaitable like a native promise and also offers the
 * `fail` and `always` members that the client API's promise type declares.
 */
export class XrmFakePromise<T> implements Xrm.Async.PromiseLike<T>, PromiseLike<T> {
  private constructor(private readonly inner: Promise<T>) {}

  public static from<T>(promise: Promise<T>): XrmFakePromise<T> {
    return new XrmFakePromise(promise);
  }

  public static resolve<T>(value: T): XrmFakePromise<T> {
    return new XrmFakePromise(Promise.resolve(value));
  }

  public static reject<T = never>(reason: Error): XrmFakePromise<T> {
    return new XrmFakePromise<T>(Promise.reject(reason));
  }

  public then<U = T, R = never>(
    onFulfilled?: Fulfilled<T, U> | null,
    onRejected?: ((reason: unknown) => R | PromiseLike<R>) | null,
  ): XrmFakePromise<U | R> {
    return new XrmFakePromise(this.inner.then(onFulfilled, onRejected));
  }

  /** Typed like the client API: the value type becomes `U` (at runtime a fulfilled value passes through). */
  public catch<U = T>(onRejected?: Rejected<U>): XrmFakePromise<U> {
    return new XrmFakePromise(this.inner.catch(onRejected)) as XrmFakePromise<U>;
  }

  public fail<U = T>(onRejected?: Rejected<U>): XrmFakePromise<U> {
    return this.catch(onRejected);
  }

  public finally<U = T>(callback: () => U | PromiseLike<U>): XrmFakePromise<U> {
    // Typed like the client API (the value type becomes `U`); at runtime the value passes through.
    return new XrmFakePromise(this.inner.finally(callback)) as unknown as XrmFakePromise<U>;
  }

  public always<U = T>(callback: () => U | PromiseLike<U>): XrmFakePromise<U> {
    return new XrmFakePromise(this.inner.then(callback, callback));
  }
}

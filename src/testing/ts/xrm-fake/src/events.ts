// SPDX-License-Identifier: MIT

/** Event sources the client API can report through `getEventSource()`. */
export type EventSource = Xrm.Attributes.Attribute | Xrm.Controls.Control | Xrm.Entity;

/** What an event context needs from the form it belongs to. */
export interface EventHost {
  readonly formContext: Xrm.FormContext;
  readonly globalContext: Xrm.GlobalContext;
}

/** Ordered handler registry; registering the same function twice keeps a single entry. */
export class HandlerList<THandler> {
  private readonly handlers: THandler[] = [];

  public add(handler: THandler): void {
    if (!this.handlers.includes(handler)) {
      this.handlers.push(handler);
    }
  }

  public remove(handler: THandler): void {
    const index = this.handlers.indexOf(handler);
    if (index >= 0) {
      this.handlers.splice(index, 1);
    }
  }

  public snapshot(): readonly THandler[] {
    return [...this.handlers];
  }
}

/** Event context passed to every handler; shared variables live for one trigger only. */
export class FakeEventContext<TArgs = null> implements Xrm.Events.EventContext {
  public constructor(
    private readonly host: EventHost,
    private readonly source: EventSource,
    private readonly args: TArgs,
    private readonly shared = new Map<string, unknown>(),
  ) {}

  public getContext(): Xrm.GlobalContext {
    return this.host.globalContext;
  }

  public getDepth(): number {
    return 1;
  }

  public getEventSource(): EventSource {
    return this.source;
  }

  public getFormContext(): Xrm.FormContext {
    return this.host.formContext;
  }

  // eslint-disable-next-line @typescript-eslint/no-unnecessary-type-parameters -- mirrors the client API declaration
  public getSharedVariable<T>(key: string): T {
    return this.shared.get(key) as T;
  }

  public setSharedVariable(key: string, value: unknown): void {
    this.shared.set(key, value);
  }

  public getEventArgs(): TArgs {
    return this.args;
  }
}

/** Runs synchronous handlers (OnChange, PreSearch, TabStateChange, ...) in registration order. */
export function runSync<TContext>(
  handlers: readonly ((context: TContext) => unknown)[],
  context: TContext,
): void {
  for (const handler of handlers) {
    handler(context);
  }
}

/** Tracks whether a handler disabled the async timeout through its event arguments. */
export class AsyncTimeoutSwitch {
  private disabled = false;

  public disable(): void {
    this.disabled = true;
  }

  public consume(): boolean {
    const wasDisabled = this.disabled;
    this.disabled = false;
    return wasDisabled;
  }
}

function isThenable(value: unknown): value is PromiseLike<unknown> {
  return (
    typeof value === "object" &&
    value !== null &&
    typeof (value as { then?: unknown }).then === "function"
  );
}

function handlerName(handler: { name: string }): string {
  return handler.name === "" ? "<anonymous>" : handler.name;
}

async function settlesInTime(value: PromiseLike<unknown>, timeoutMs: number): Promise<boolean> {
  let timer: ReturnType<typeof setTimeout> | undefined;
  const settled = Promise.resolve(value).then(() => true);
  const timeout = new Promise<false>((resolve) => {
    timer = setTimeout(() => {
      resolve(false);
    }, timeoutMs);
  });
  try {
    const inTime = await Promise.race([settled, timeout]);
    if (!inTime) {
      // A late rejection must not surface as an unhandled rejection; the timeout is already reported.
      settled.catch(() => undefined);
    }
    return inTime;
  } finally {
    clearTimeout(timer);
  }
}

/**
 * Runs OnLoad/OnSave handlers one after another. A handler that returns a promise is awaited before
 * the next one starts, at most `timeoutMs` unless it called `disableAsyncTimeout()`.
 * Returns the names of handlers that exceeded the limit. Errors and rejections propagate.
 */
export async function runAsync<TContext>(
  handlers: readonly ((context: TContext) => unknown)[],
  context: TContext,
  timeoutMs: number,
  timeoutSwitch: AsyncTimeoutSwitch,
): Promise<string[]> {
  const timedOut: string[] = [];
  for (const handler of handlers) {
    const result = handler(context);
    const unlimited = timeoutSwitch.consume();
    if (!isThenable(result)) {
      continue;
    }
    if (unlimited) {
      await result;
    } else if (!(await settlesInTime(result, timeoutMs))) {
      timedOut.push(handlerName(handler));
    }
  }
  return timedOut;
}

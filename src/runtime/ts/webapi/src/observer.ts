// SPDX-License-Identifier: MIT

/** Kind of request the client sends. */
export type WebApiOperation = "create" | "retrieve" | "retrieveMultiple" | "update" | "delete";

/** One request, reported before it is sent. Every page of a paged read is one request. */
export interface WebApiRequestInfo {
  readonly operation: WebApiOperation;
  readonly table: string;
}

/** Diagnostics hook: told about every request the client sends. */
export interface IWebApiRequestObserver {
  onRequest(info: WebApiRequestInfo): void;
}

/** Default observer: counts requests in total and per operation. */
export class RequestCounter implements IWebApiRequestObserver {
  private readonly counts = new Map<WebApiOperation, number>();
  private sum = 0;

  get total(): number {
    return this.sum;
  }

  count(operation: WebApiOperation): number {
    return this.counts.get(operation) ?? 0;
  }

  onRequest(info: WebApiRequestInfo): void {
    this.sum += 1;
    this.counts.set(info.operation, this.count(info.operation) + 1);
  }

  reset(): void {
    this.sum = 0;
    this.counts.clear();
  }
}

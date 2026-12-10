// SPDX-License-Identifier: MIT

/** Error thrown by the fake when a test misuses it or reaches a member it does not implement. */
export class PcfFakeError extends Error {
  public override readonly name = "PcfFakeError";
}

/** Throws for a member of the PCF API that the fake does not implement. */
export function unsupported(member: string): never {
  throw new PcfFakeError(`${member} is not supported by the PCF fake.`);
}

/** A recorded call of a recorder member. */
export interface RecordedCall<TMethod extends string = string> {
  readonly method: TMethod;
  readonly args: readonly unknown[];
}

// SPDX-License-Identifier: MIT
export type DiErrorKey = "di.cycle" | "di.missingRegistration";

/** Error carrying a stable key and parameters; user-facing text is resolved elsewhere. */
export class DiError extends Error {
  constructor(
    readonly key: DiErrorKey,
    readonly params: Readonly<Record<string, unknown>>,
    message: string,
  ) {
    super(message);
    this.name = "DiError";
  }
}

export function cycleError(path: readonly string[]): DiError {
  return new DiError("di.cycle", { path }, `Dependency cycle: ${path.join(" -> ")}`);
}

export function missingRegistrationError(token: string, path: readonly string[]): DiError {
  return new DiError(
    "di.missingRegistration",
    { token, path },
    `No registration for ${token} (required by: ${path.join(" -> ") || "root"})`,
  );
}

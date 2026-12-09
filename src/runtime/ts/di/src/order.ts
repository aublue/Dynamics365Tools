// SPDX-License-Identifier: MIT
import { cycleError } from "./errors.ts";
import { keyName } from "./token.ts";
import type { Class, Container, Dep } from "./types.ts";

type AnyClass = Class<unknown>;
export type RunsAfter = (cls: AnyClass) => readonly AnyClass[] | undefined;

const staticRunsAfter: RunsAfter = (cls) => (cls as { runsAfter?: readonly AnyClass[] }).runsAfter;

function predecessors(cls: AnyClass, set: ReadonlySet<AnyClass>, runsAfter: RunsAfter): AnyClass[] {
  const injected = (cls as { inject?: readonly Dep[] }).inject;
  // Missing lists and tokens are never members of the set, so only classes survive the filter.
  return [injected, runsAfter(cls)].flat().filter((c): c is AnyClass => set.has(c as AnyClass));
}

/**
 * Orders classes so every class comes after the classes it injects and the
 * ones listed in `runsAfter` (default: `static runsAfter`). Predecessors are
 * emitted right before their dependent, otherwise the declared order is kept.
 * Throws a `di.cycle` error on cycles.
 */
export function topologicalOrder(
  classes: readonly AnyClass[],
  runsAfter: RunsAfter = staticRunsAfter,
): AnyClass[] {
  const set = new Set(classes);
  const done = new Set<AnyClass>();
  const stack = new Set<AnyClass>();
  const out: AnyClass[] = [];
  const visit = (cls: AnyClass): void => {
    if (done.has(cls)) return;
    if (stack.has(cls)) {
      const path = [...stack];
      throw cycleError([...path.slice(path.indexOf(cls)), cls].map(keyName));
    }
    stack.add(cls);
    predecessors(cls, set, runsAfter).forEach(visit);
    stack.delete(cls);
    done.add(cls);
    out.push(cls);
  };
  classes.forEach(visit);
  return out;
}

/**
 * Registers every not yet registered class as its own key (singleton) and
 * resolves all of them in dependency order. Returns instances in run order.
 */
export function resolveAll<T>(
  container: Container,
  classes: readonly Class<T>[],
  runsAfter?: RunsAfter,
): T[] {
  const ordered = topologicalOrder(classes, runsAfter) as Class<T>[];
  for (const cls of ordered) {
    if (!container.has(cls)) container.useClass(cls, cls as never);
  }
  return ordered.map((cls) => container.resolve(cls));
}

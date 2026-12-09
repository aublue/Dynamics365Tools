// SPDX-License-Identifier: AGPL-3.0-only

/** Aggregated counters of a Cobertura report. */
export interface CoberturaSummary {
  readonly linesValid: number;
  readonly linesCovered: number;
  readonly branchesValid: number;
  readonly branchesCovered: number;
}

function readCounter(rootTag: string, name: string): number {
  const match = new RegExp(`\\s${name}="(\\d+)"`).exec(rootTag);
  if (match?.[1] === undefined) {
    throw new Error(`Cobertura report is missing the "${name}" attribute on <coverage>.`);
  }
  return Number(match[1]);
}

/** Reads the totals from the root `<coverage>` element of a Cobertura XML document. */
export function parseCobertura(xml: string): CoberturaSummary {
  const rootTag = /<coverage\s[^>]*>/.exec(xml)?.[0];
  if (rootTag === undefined) {
    throw new Error("Not a Cobertura report: <coverage> element not found.");
  }
  return {
    linesValid: readCounter(rootTag, "lines-valid"),
    linesCovered: readCounter(rootTag, "lines-covered"),
    branchesValid: readCounter(rootTag, "branches-valid"),
    branchesCovered: readCounter(rootTag, "branches-covered"),
  };
}

/** Percentage covered; a metric with nothing to cover counts as fully covered. */
export function percentage(covered: number, valid: number): number {
  return valid === 0 ? 100 : (covered / valid) * 100;
}

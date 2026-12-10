// SPDX-License-Identifier: MIT
import { PcfFakeError } from "./errors.ts";

const XML_ENTITIES: readonly (readonly [string, string])[] = [
  ["&lt;", "<"],
  ["&gt;", ">"],
  ["&quot;", '"'],
  ["&apos;", "'"],
  ["&amp;", "&"],
];

function decodeXml(text: string): string {
  return XML_ENTITIES.reduce((result, [entity, char]) => result.replaceAll(entity, char), text);
}

const DATA_ENTRY = /<data\s+name="([^"]*)"([^>]*)>\s*<value>([\s\S]*?)<\/value>/g;
const EMBEDDED_FILE = /\b(?:type|mimetype)=/;

/**
 * Reads the `<data name="..."><value>...</value></data>` entries of a resx file into a map. Entries
 * with a `type` or `mimetype` attribute (embedded files) are skipped. Only the XML entities are decoded.
 */
export function parseResx(resx: string): Record<string, string> {
  const entries: Record<string, string> = {};
  // The pattern has three groups that always participate, so every match carries all of them.
  for (const match of resx.matchAll(DATA_ENTRY) as IterableIterator<
    [string, string, string, string]
  >) {
    const [, name, attributes, value] = match;
    if (!EMBEDDED_FILE.test(attributes)) {
      entries[decodeXml(name)] = decodeXml(value);
    }
  }
  return entries;
}

/**
 * `context.resources`. Strings come from a resx-like map (see {@link parseResx}); `getString` of an
 * unknown id throws so a missing translation fails the test. Files are served by id from a second map.
 */
export class FakeResources implements ComponentFramework.Resources {
  private readonly strings: ReadonlyMap<string, string>;
  private readonly files: ReadonlyMap<string, string>;

  public constructor(
    strings: Readonly<Record<string, string>> = {},
    files: Readonly<Record<string, string>> = {},
  ) {
    this.strings = new Map(Object.entries(strings));
    this.files = new Map(Object.entries(files));
  }

  public getString(id: string): string {
    const value = this.strings.get(id);
    if (value === undefined) {
      throw new PcfFakeError(`Resource string '${id}' is not defined.`);
    }
    return value;
  }

  public getResource(id: string, success: (data: string) => void, failure: () => void): void {
    const data = this.files.get(id);
    if (data === undefined) {
      failure();
    } else {
      success(data);
    }
  }
}

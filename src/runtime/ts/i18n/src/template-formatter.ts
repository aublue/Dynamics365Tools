// SPDX-License-Identifier: MIT
import { formatValue, type TranslationParams } from "./value-formatter.ts";

const NAME_CHARACTER = /^[A-Za-z0-9_]$/;

/**
 * Replaces `{name}` placeholders. `{{` and `}}` produce literal braces. A placeholder without a value,
 * and any brace that does not start a valid placeholder, stays as written. Values are inserted verbatim.
 */
export function formatTemplate(template: string, params: TranslationParams): string {
  let output = "";
  let index = 0;
  // Stryker disable next-line EqualityOperator: equivalent, charAt past the end yields "" and appends nothing.
  while (index < template.length) {
    const character = template.charAt(index);
    if ((character === "{" || character === "}") && template.charAt(index + 1) === character) {
      output += character;
      index += 2;
    } else if (character === "{") {
      const result = readPlaceholder(template, index, params);
      output += result.text;
      index = result.next;
    } else {
      output += character;
      index += 1;
    }
  }
  return output;
}

function readPlaceholder(
  template: string,
  start: number,
  params: TranslationParams,
): { text: string; next: number } {
  const nameStart = start + 1;
  let end = nameStart;
  while (NAME_CHARACTER.test(template.charAt(end))) {
    end += 1;
  }
  const name = template.slice(nameStart, end);
  if (name.length > 0 && template.charAt(end) === "}" && Object.hasOwn(params, name)) {
    return { text: formatValue(params[name]), next: end + 1 };
  }
  return { text: "{", next: nameStart };
}

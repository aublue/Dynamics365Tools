// SPDX-License-Identifier: MIT
import { RuleTester } from "eslint";
import { describe, it } from "vitest";
import { noParentDom } from "../src/rules/no-parent-dom.ts";
import { noStringAttributeAccess } from "../src/rules/no-string-attribute-access.ts";
import { noSyncXhr } from "../src/rules/no-sync-xhr.ts";
import { noXrmPage } from "../src/rules/no-xrm-page.ts";

RuleTester.describe = describe;
RuleTester.it = it;
RuleTester.itOnly = it.only;

const tester = new RuleTester({ languageOptions: { ecmaVersion: 2022, sourceType: "module" } });

tester.run("no-string-attribute-access", noStringAttributeAccess, {
  valid: [
    "formContext.getAttribute(Fields.Name);",
    "formContext.getControl(name);",
    "formContext.getAttribute(0);",
    "formContext.getAttribute();",
    "formContext.getAttribute(`${name}`);",
    "formContext.getAttribute(...names);",
    "formContext.getName('name');",
    "getAttribute('name');",
    "formContext[method]('name');",
    "formContext[0]('name');",
    "formContext[getAttribute]('name');",
    "formContext[true]('name');",
    "formContext?.[getControl]('name');",
  ],
  invalid: [
    {
      code: "formContext.getAttribute('name');",
      errors: [{ messageId: "literal", data: { method: "getAttribute" } }],
    },
    {
      code: 'formContext.getControl("name");',
      errors: [{ messageId: "literal", data: { method: "getControl" } }],
    },
    { code: "formContext.getAttribute(`name`);", errors: [{ messageId: "literal" }] },
    { code: "formContext['getAttribute']('name');", errors: [{ messageId: "literal" }] },
    { code: "formContext?.getAttribute('name');", errors: [{ messageId: "literal" }] },
  ],
});

tester.run("no-xrm-page", noXrmPage, {
  valid: [
    "Xrm.Navigation.openForm(x);",
    "Xrm['Navigation'];",
    "Xrm[page];",
    "other.Page;",
    "page.Page;",
    "Page;",
    "function f(Xrm) { return Xrm.Page; }",
    "window.Other.Page;",
    "getXrm().Page;",
    "Xrm[Page];",
    "this.Page;",
  ],
  invalid: [
    { code: "Xrm.Page.getAttribute(x);", errors: [{ messageId: "xrmPage" }] },
    { code: "Xrm['Page'];", errors: [{ messageId: "xrmPage" }] },
    { code: "window.Xrm.Page;", errors: [{ messageId: "xrmPage" }] },
    { code: "parent.Xrm['Xrm'].Page;", errors: [{ messageId: "xrmPage" }] },
  ],
});

tester.run("no-sync-xhr", noSyncXhr, {
  valid: [
    "request.open('GET', url, true);",
    "request.open('GET', url);",
    "request.open('GET', url, flag);",
    "request.open('GET', url, 'false');",
    "request.open(false);",
    "request.send(null, null, false);",
    "open('GET', url, false);",
    "request[method]('GET', url, false);",
  ],
  invalid: [
    { code: "request.open('GET', url, false);", errors: [{ messageId: "syncXhr" }] },
    {
      code: "const r = new XMLHttpRequest(); r.open('POST', url, false, user);",
      errors: [{ messageId: "syncXhr" }],
    },
    { code: "r['open']('GET', url, false);", errors: [{ messageId: "syncXhr" }] },
  ],
});

tester.run("no-parent-dom", noParentDom, {
  valid: [
    "const a = parent.name;",
    "const a = top.location;",
    "const a = window.location;",
    "const a = window.document;",
    "const a = document.title;",
    "const a = other.parent;",
    "const a = other.document;",
    "const a = window[name];",
    "const a = window[parent];",
    "const a = parent[document];",
    "getParent().document;",
    "const a = constructor.document;",
    "function f(parent) { return parent.document; }",
    "function f(window) { return window.parent; }",
    "function f(document) { return document.getElementById('x'); }",
  ],
  invalid: [
    {
      code: "const a = parent.document;",
      errors: [{ messageId: "dom", data: { access: "parent.document" } }],
    },
    {
      code: "const a = top.document;",
      errors: [{ messageId: "dom", data: { access: "top.document" } }],
    },
    {
      code: "const a = window.parent;",
      errors: [{ messageId: "dom", data: { access: "window.parent" } }],
    },
    {
      code: "const a = window.top;",
      errors: [{ messageId: "dom", data: { access: "window.top" } }],
    },
    {
      code: "document.getElementById('x');",
      errors: [{ messageId: "dom", data: { access: "document.getElementById" } }],
    },
    { code: "window['parent'].foo;", errors: [{ messageId: "dom" }] },
    { code: "window.parent.document;", errors: [{ messageId: "dom" }] },
  ],
});

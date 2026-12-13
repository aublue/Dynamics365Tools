# 60. MCP screenshot tool with a headless browser

- Status: Accepted
- Date: 2026-12-13

## Context

Agents that change forms, views, ribbons or front-end code need to show what the result looks like: in a pull
request, in documentation or to check their own work. A screenshot of the Unified Interface needs a real browser
session against the environment, which the MCP server did not have. The on-premises smoke tests already drove a
headless Firefox through Playwright with the requests forwarded over an NTLM client (ADR 0053); this decision turns
that into a product feature.

## Decision

- **New library `D365Tools.Browser`** (AGPL) with Microsoft.Playwright (MIT; driver package `playwright-core`
  Apache-2.0). `PlaywrightPlatform` is `none` for the whole repository, so no Node.js binaries (about 700 MB) are
  copied or packed; only the driver's JavaScript package goes to `.playwright/package`. The driver runs on the Node.js
  of the machine (`DVT_BROWSER_NODE`, `PLAYWRIGHT_NODEJS_PATH`, then `node` on `PATH`), which every project of the
  repository already needs.
- **Firefox is installed explicitly** with `d365tools-mcp browser install`, which runs the driver's installer of the
  same Playwright version, so the browser build always matches. It is downloaded into the user's Playwright cache and
  never redistributed. The server never downloads a browser on its own; without it the tool reports the command.
  `dvt` stays free of Playwright.
- **One tool, `capture_screenshot`, in a new `screenshots` toolset**, read-only. Targets: form (record or new form,
  optional form id), tab, section, control (field, subgrid, PCF control) on a form, command bar, view, dashboard,
  web resource, custom page and any `main.aspx` page by its query parameters. No external URLs: every target is a
  relative `main.aspx` URL built from checked names and ids (`[A-Za-z0-9_.{}-]`, at most 128 characters).
- **Element crops use the `data-id` attributes of the Unified Interface** (`tablist-*`, `tabpanel-*`,
  `section[data-id]`, `*-FieldSectionItemContainer`, `dataSetRoot_*`, the command bar outside the top bar), checked
  live on 9.1 on-premises. A missing element is an error, not a silent full-page image.
- **Waiting**: the page's ready element, then half a second without running requests and without visible progress
  indicators, within the timeout. A page that never settles is captured anyway and marked `"stable": false`, because
  an image of a slow page is still useful and the agent can retry.
- **Request routing**: every request of the page goes through the server's authenticated `HttpClient` (managed NTLM,
  no redirects, no cookie container, optional host address for labs without DNS). Icon fonts from the Microsoft CDN
  (`spoprod-a.akamaihd.net`, `res-1.cdn.office.net`, `GET` below `/files/fabric/assets/`) load directly without
  credentials, because forwarding them to the environment host hung the capture while waiting for fonts. All other
  hosts (telemetry) are blocked. Service workers are blocked, because their requests would bypass the router.
- **Authentication**: on-premises profiles with Windows authentication only. Online profiles would need a browser
  sign-in with a token cookie, which is out of scope; they get the error `browser.authentication.unsupported`.
- **Language**: a capture in another language switches `usersettings.uilanguageid` of the signed-in user to a
  provisioned language and restores it in `finally`. Because this touches a user setting, it is allowed for Dev
  profiles only, and captures are serialized so two captures never overlap their switches.
- **Masking**: the requested columns are marked in the page (fields, header fields, grid cells under the column
  header) and painted black by Playwright. Columns the access policy denies are always masked; the record title is
  masked with the primary name column. The notification banner is hidden unless asked for.
- **Output**: the MCP response carries a short JSON text and the PNG as image content, scaled down on a canvas of the
  same browser until it fits `--screenshot-budget` (default 800 000 bytes). No image library is added.
- **Saving**: only with `--project-root`, to `docs/screenshots/<name>.png` and `<name>.json`. The default name is
  derived from the target, scope, language and viewport only, so capturing again replaces the file and the change is
  one image diff. Names are `[a-z0-9][a-z0-9_-]{0,99}`; `docs`, `docs/screenshots` and the files must not be links.
  The metadata names profile, environment type, host and organization (never credentials), target, solution versions
  (optional, one query), the commit of the project (read from the git files, no process) and the UTC time.
- **Guards**: only the stdio server registers the tool (the hosted HTTP server has no browser); production profiles
  need `--allow-production-screenshots`; `--screenshot-rate-limit` (default 10 per minute) uses the write rate
  limiter with its own error key; every call is audited like any other tool.
- **Browser lifecycle**: one headless Firefox per server process, started on the first capture, one capture at a
  time, closed after `--browser-idle-timeout` (default 300 s) and restarted when the browser processes use more than
  `--browser-memory-limit` (default 1536 MB, measured from `/proc` on Linux) or after an unexpected failure.
- **Not done now**: a `dvt screenshot` command (it would pull Playwright into `dvt`; the MCP tool covers the agent use
  case), Firefox libraries in the dev container image (not verified there yet), online authentication.

## Data protection

Screenshots show whatever the page shows, including personal data in places the mask does not know (timeline,
images, web resources, PCF controls). The documentation tells users to capture test data, to mask the remaining
columns and to review an image before committing it. Images are not logged and the audit records no values.

## Consequences

- The MCP host package carries the driver's JavaScript package (about 10 MB) but no Node.js or browser binaries.
- The screenshot tool needs Node.js and a one-time Firefox install on the machine that runs the server.
- Selectors of the Unified Interface may change between versions; they live in one class (`PagePlan`) with tests,
  and the live tests on the lab show a break.

## Revisit when

- Online environments need screenshots (browser sign-in, token cookie).
- The dev container should run the tool (add the Firefox runtime libraries to its image).
- The Unified Interface changes its `data-id` attributes.

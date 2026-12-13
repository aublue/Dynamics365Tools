<!-- SPDX-License-Identifier: AGPL-3.0-only -->

# D365Tools.Browser

Headless Firefox on the Unified Interface of a Dynamics 365 environment, for screenshots of forms, tabs, sections,
controls, views, subgrids, dashboards, command bars, web resources and custom pages (ADR 0060). Used by the
`capture_screenshot` tool of the MCP server. License: AGPL-3.0-only. Target framework: `net11.0`.

## Building blocks

| Type                                     | Purpose                                                                                                                                                                  |
| ---------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `CaptureTarget`, `CaptureRequest`        | What to capture (kind, table, ids, tab, section, control, command bar) and how (scope, viewport, language, timeout, mask, banner, preview budget).                       |
| `PagePlan`                               | Turns a target into a relative `main.aspx` URL, the element that marks the page as ready, the tab to select and the element to crop to. Names are checked.               |
| `PageCapturer`                           | Opens the page, waits for ready and stable (no request, no progress indicator), selects the tab, masks, hides the banner and takes the PNG.                              |
| `Masking`                                | Marks fields, header fields, the record title and grid columns of the masked columns; Playwright paints them black.                                                      |
| `UserLanguage`                           | Switches the user's interface language for one capture and restores it (`usersettings.uilanguageid`, provisioned languages only).                                        |
| `ImageFit`, `PngImage`                   | Scales a PNG down on a canvas of the same browser until it fits a byte budget; reads the PNG size.                                                                       |
| `EnvironmentRouter`, `EnvironmentClient` | Every request of the page goes through an authenticated `HttpClient` (Windows authentication, optional host address); icon fonts load directly, other hosts are blocked. |
| `SharedBrowser`, `BrowserSession`        | One browser per process: lazy start, one capture at a time, idle shutdown, restart above a memory limit, restart after an unexpected failure.                            |
| `DriverSetup`                            | Finds Node.js for the Playwright driver and installs the pinned Firefox build (`d365tools-mcp browser install`).                                                         |

## Runtime requirements

- Node.js on the machine: `DVT_BROWSER_NODE`, `PLAYWRIGHT_NODEJS_PATH` or `node` on `PATH`. The package's own Node
  binaries are not shipped (`PlaywrightPlatform` is `none`); only the driver's JavaScript package is copied to
  `.playwright/package`.
- The Firefox build of the Playwright version, installed once into the Playwright cache
  (`~/.cache/ms-playwright`, or `PLAYWRIGHT_BROWSERS_PATH`) with `d365tools-mcp browser install`. It is downloaded by
  the user and never redistributed. A system Firefox does not work, Playwright needs its own build.
- The Linux libraries Firefox needs (GTK 3, NSS, ALSA and others); `npx playwright install-deps firefox` lists them.

## Dependencies

| Package                | License                                              |
| ---------------------- | ---------------------------------------------------- |
| `Microsoft.Playwright` | MIT; its driver package `playwright-core` Apache-2.0 |
| Firefox (downloaded)   | MPL-2.0                                              |

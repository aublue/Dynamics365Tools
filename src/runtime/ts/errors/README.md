# @d365tools/errors

Key-based end-user errors: `D365Error` carries an i18n key and arguments instead of a text, and `formatErrorMessage` renders the translated text in the `text (code)` format users see. The same format as the .NET runtime (`D365Tools.Runtime.Errors`).

License: MIT. Published from `npm run pack:all` (ADR 0051); inside the Dynamics365Tools repository the workspace resolves to its TypeScript sources.

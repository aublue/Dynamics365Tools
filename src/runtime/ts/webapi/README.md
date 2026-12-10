# @d365tools/webapi

Small typed Dataverse Web API client for form scripts and PCF. It wraps `Xrm.WebApi` (or PCF
`context.webAPI`) behind a transport interface, so logic stays testable and the platform object is
never used directly.

License: MIT. Design: ADR 0040.

## Use

Tables are described by generated descriptors (`logicalName`, `entitySetName`, `fields`).

```ts
const filters = createFilters(accountTable);

const accounts = await client.retrieveMultiple(accountTable, {
  columns: ["name", "revenue", "primarycontactid"], // required
  filter: filters.and(filters.startswith("name", "Con"), filters.gt("revenue", 1000)),
  orderBy: [{ field: "name" }],
  top: 50,
  formattedValues: true, // display texts in `$formatted`
});

const id = await client.create(accountTable, {
  name: "Contoso",
  primarycontactid: bindLookup(contactTable, contactId), // primarycontactid@odata.bind
});
await client.update(accountTable, id, { revenue: 5 });
await client.delete(accountTable, id);
```

- `retrieve(table, id, columns, { formattedValues?, expand? })`
- `retrieveMultiple(table, query)` collects all pages; `retrievePages` yields page by page.
- Filters: `eq ne gt lt ge le contains startswith endswith isNull isNotNull and or not`. Strings and
  GUIDs are validated and escaped, dates are formatted.
- Errors are `D365Exception`s with `webapi.*` keys (`notFound`, `duplicate`, `accessDenied`,
  `throttled`, `invalidRequest`, `serverError`, `unexpected`, `invalidArgument`, `invalidResponse`).
  Add `webApiMessages` to the translation catalog. Raw server messages only go to the logger.

## Dependency injection

`registerWebApi(container)` registers `WebApiTokens.Client`. The package does not depend on
form-runtime; it needs a logger registered under `LoggerToken` of `@d365tools/logging` (the token that
form-runtime exposes as `Tokens.Logger`). The transport defaults to the global `Xrm.WebApi`, read on
every call; in PCF register `context.webAPI` as `WebApiTokens.Transport` first. Register a custom
`WebApiTokens.RequestObserver` to receive every request; the default `RequestCounter` counts them.

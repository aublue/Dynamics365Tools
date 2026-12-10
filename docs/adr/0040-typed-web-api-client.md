# 40. Typed Web API client over a transport interface

- Status: Accepted
- Date: 2026-12-10

## Context

Form scripts and PCF components need to read and write Dataverse data without raw `fetch`, string-built URLs or untyped records. Both platforms offer a similar API (`Xrm.WebApi`, `context.webAPI`), and logic must not touch either directly so it stays testable.

## Decision

- `@d365tools/webapi` wraps the platform API behind a small `IWebApiTransport` interface. `Xrm.WebApi` and PCF `context.webAPI` satisfy it structurally; a fake can replace it in tests.
- The client is driven by table descriptors (`logicalName`, `entitySetName`, `fields`) that a generator will emit. Callers use property names; the client maps them to columns (lookups become `_<column>_value` for reading and `<navigation>@odata.bind` for writing).
- Columns are mandatory on every read. There is no way to read all columns.
- Filter values are checked against the column kind. String literals double single quotes and are then percent-encoded, because the platform client passes the option string on without encoding. GUIDs are validated, dates are written as ISO instants or date-only values.
- Paging follows `@odata.nextLink` by passing its query part to the next call; a link without a query or one that repeats the previous query is an error.
- Display texts are opt-in (`formattedValues`). The `Prefer` annotation value is passed to the transport; transports that cannot set headers ignore it and the client only returns display texts when asked.
- Failures are mapped from Dataverse error codes and HTTP status to `webapi.*` keys. Raw messages go to the logger only.
- Every request is reported to an injectable `IWebApiRequestObserver`; the default counts requests.

## Consequences

- Early-bound access stays the only way to reach the Web API from scripts and PCF.
- The package depends on `@d365tools/form-runtime` for the shared logger and `Xrm.WebApi` tokens.
- Batching (`executeMultiple`), actions and functions, and `$count`/aggregates are not covered yet.

## Revisit when

- The descriptor generator exists and fixes the final descriptor shape.
- Batching or service-protection retry (`Retry-After`) is needed.

# D365Tools.Testing.Data

An in-memory `IOrganizationService` for unit tests of Dataverse code (MIT). It keeps rows in memory, behaves like
Dataverse for the supported messages and reports faults with the documented Dataverse error codes. It also counts
roundtrips, so tests can keep the number of service calls in check.

Targets: `net462` (against `Microsoft.CrmSdk.CoreAssemblies`) and `net11.0` (against
`Microsoft.PowerPlatform.Dataverse.Client`, which adds `IOrganizationServiceAsync` and `IOrganizationServiceAsync2`).

## Quick start

```csharp
var service = new InMemoryOrganizationService(new InMemoryServiceOptions { UtcNow = () => fixedTime });
service.Seed(new Account { Id = accountId, Name = "Contoso" });   // arrange; not counted as roundtrips

new AccountService(service).Rename(accountId, "Fabrikam");        // code under test

Assert.AreEqual("Fabrikam", service.Rows<Account>().Single().Name); // inspect; not counted
service.Diagnostics.AssertRoundtrips(1);
```

Rows come back as plain `Entity` instances; convert them with `ToEntity<T>()`. Early-bound entities and requests are
accepted everywhere.

## API

| Member                                                                                               | Purpose                                                                                                                                                |
| ---------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------ |
| `Create`, `Retrieve`, `Update`, `Delete`, `Associate`, `Disassociate`, `RetrieveMultiple`, `Execute` | `IOrganizationService`                                                                                                                                 |
| `*Async` (net11.0)                                                                                   | `IOrganizationServiceAsync2`; failures and cancellation are reported through the task                                                                  |
| `Seed(params Entity[])`                                                                              | Adds test data with the same defaults and checks as `Create`, without counting roundtrips                                                              |
| `Rows(string)`, `Rows<T>()`                                                                          | Copies of the stored rows in creation order, without counting roundtrips                                                                               |
| `RegisterRequestHandler(name, handler)`, `RegisterRequestHandler<TRequest>(handler)`                 | Stubs for other messages, for example Custom APIs; a handler for a built-in name replaces it                                                           |
| `Metadata`                                                                                           | Optional table and relationship metadata (see below)                                                                                                   |
| `Diagnostics`                                                                                        | `TotalRoundtrips`, `RoundtripsByRequest`, `RoundtripsOf(name)`, `RoundtripsOf<TRequest>()`, `Requests`, `Warnings`, `AssertRoundtrips(max)`, `Reset()` |
| `Options`                                                                                            | `UserId`, `BusinessUnitId`, `OrganizationId`, `UtcNow`                                                                                                 |

Every call of a service method or of `Execute` counts as one roundtrip, under the request name (`Create`,
`RetrieveMultiple`, ...). The requests inside `ExecuteMultiple` and `ExecuteTransaction` travel in that one roundtrip.
`AssertRoundtrips(max)` throws `InvalidOperationException` with the counts per request when the budget is exceeded.
Reads with `ColumnSet(true)` (or `all-attributes`) work but add an entry to `Diagnostics.Warnings`.

## Messages

| Message                     | Behaviour                                                                                                                                                                                                                           |
| --------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Create`                    | Uses the given id (`Id` or primary id column) or generates one. Sets `createdon`, `modifiedon`, `createdby`, `modifiedby`; defaults `ownerid` (calling user), `statecode` 0 and `statuscode` 1. A taken id gives `DuplicateRecord`. |
| `Retrieve`                  | Returns the primary id and the requested non-null columns. Target by id or alternate key. `RelatedEntitiesQuery` is not supported.                                                                                                  |
| `Update`                    | Partial update by id, primary id column or alternate key (`Entity.KeyAttributes`); sets `modifiedon`/`modifiedby`. State changes are updates of `statecode`/`statuscode`.                                                           |
| `Delete`                    | Removes the row and its many-to-many association rows.                                                                                                                                                                              |
| `Upsert`                    | Updates when a row with the id or alternate key exists, else creates it (with the key values).                                                                                                                                      |
| `Associate`, `Disassociate` | Need a registered relationship. Many-to-many: rows in the intersect table (queryable with link entities); duplicates give `DuplicateRecord`. One-to-many: sets or clears the lookup column, from either side.                       |
| `RetrieveMultiple`          | See query support below.                                                                                                                                                                                                            |
| `ExecuteMultiple`           | Honours `ContinueOnError` and `ReturnResponses`; faulted items carry the fault. Missing settings count as both false.                                                                                                               |
| `ExecuteTransaction`        | All or nothing: a failing request rolls back all changes and throws a fault whose detail is an `ExecuteTransactionFault` with `FaultedRequestIndex`.                                                                                |
| `WhoAmI`                    | Returns the ids from `Options`.                                                                                                                                                                                                     |

Any other request throws `NotSupportedException` that names the request and lists the supported ones.

## Faults

Faults are `FaultException<OrganizationServiceFault>` with these codes (constants in `DataverseErrorCodes`):

| Situation                                                              | Code                                    |
| ---------------------------------------------------------------------- | --------------------------------------- |
| Row not found (id or alternate key)                                    | `ObjectDoesNotExist` (0x80040217)       |
| Id already used, rows already associated                               | `DuplicateRecord` (0x80040237)          |
| Alternate key values already used                                      | `DuplicateRecordEntityKey` (0x80060892) |
| Unknown column of a registered table                                   | `QueryBuilderNoAttribute` (0x80041103)  |
| Unknown table (with `RequireRegisteredTables`)                         | `QueryBuilderNoEntity` (0x80041102)     |
| Wrong value type, missing id, unregistered relationship, unknown alias | `InvalidArgument` (0x80040203)          |

## Metadata (optional)

Without metadata every table and column is accepted. Registered tables are checked like Dataverse does:

```csharp
service.Metadata
    .AddTable<Account>()                                          // from the generated early-bound class
    .AddTable(TableDefinition.FromEarlyBound<Acme_Project>()
        .WithAlternateKey(Acme_Project.Keys.Acme_ProjectNumber, Acme_Project.Fields.Acme_Number))
    .AddRelationship(RelationshipDefinition.ManyToMany(
        Acme_Project.Relationships.Acme_project_contact, intersectTable,
        Acme_Project.EntityLogicalName, Acme_Project.PrimaryIdAttribute,
        Contact.EntityLogicalName, Contact.PrimaryIdAttribute))
    .AddRelationship(RelationshipDefinition.OneToMany(
        Account.Relationships.Acme_account_acme_project, Account.EntityLogicalName,
        Acme_Project.EntityLogicalName, Acme_Project.Fields.Acme_AccountId));
service.Metadata.RequireRegisteredTables = true;                  // optional: unknown tables are faults
```

A table definition maps each column to the .NET type of its SDK value (`string`, `int`, `long`, `decimal`, `double`,
`bool`, `DateTime`, `Guid`, `byte[]`, `Money`, `OptionSetValue`, `OptionSetValueCollection`, `EntityReference`).
For registered tables, writes and queries with unknown columns and writes with values of another type are faults, and
the system columns set on create are only set when the table declares them. Alternate keys are enforced on create and
update.

## Query support

`QueryExpression`, `QueryByAttribute` and FetchXml are translated into one model and run by the same engine.

- Conditions: `Equal`, `NotEqual`, `Null`, `NotNull`, `In`, `Like` (`%`, `_`), `GreaterThan`, `GreaterEqual`,
  `LessThan`, `LessEqual`, `Between` on text, numbers, money, choices, lookups, booleans, dates and ids. FetchXml:
  `eq`, `ne`/`neq`, `null`, `not-null`, `in`, `like`, `gt`, `ge`, `lt`, `le`, `between`.
- Text compares without case. Lookups compare by id, choices by value, money by amount. Text arguments (as in
  FetchXml) are converted to the type of the column (`1`/`0`/`true`/`false` for booleans, ISO dates in UTC).
- Comparisons with a missing column are false (also for `NotEqual`), as in SQL.
- `AND`/`OR` filters, nested.
- Link entities, one level: inner and left outer joins, alias (default `<table><position>`, for example `contact1`),
  columns (returned as `AliasedValue` named `alias.column`), link criteria, conditions on the alias in the main
  filter (`ConditionExpression.EntityName`, FetchXml `entityname`).
- Orders on the main table (null first in ascending order), `TopCount` / `top`.
- Paging with `PageInfo` (`Count`, `PageNumber`, `PagingCookie`, `ReturnTotalRecordCount`) or FetchXml `count`,
  `page`, `paging-cookie`, `returntotalrecordcount`. Paging cookies have the Dataverse shape; a returned cookie
  continues after its last row.
- Without orders, rows come back in creation order.

Not supported (throws `NotSupportedException` that names the feature and lists the supported subset): other
condition operators (for example `BeginsWith`, `Contains`, date operators such as `Today`, hierarchy operators),
`Distinct`, nested link entities, other join types (`exists`, `in`, `any`, ...), orders on link entities, aggregates
and grouping, FetchXml elements other than the ones above.

## Limits

- No plug-in pipeline, security roles, business rules, calculated or rollup columns, formatted values, cascade
  behaviour of one-to-many relationships (deleting a referenced row keeps the lookups), currency handling, or
  `RetrieveRequest.RelatedEntitiesQuery`.
- Ids are random (`Guid.NewGuid`); rows without orders are returned in creation order, not in Dataverse's order.
- Joining a one-to-many link returns one row per match; paging cookies then refer to the main row id.
- Lookups by alternate key inside column values (an `EntityReference` with `KeyAttributes`) are not resolved.
- Messages of faults and exceptions are English, as in Dataverse; they are not localized.

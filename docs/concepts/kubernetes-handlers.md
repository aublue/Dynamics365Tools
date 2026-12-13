# Kubernetes handlers: Dataverse work processed in a cluster

- Status: Concept (no production code). Decision record: [ADR 0059](../adr/0059-kubernetes-handlers.md) (Proposed)
- Date: 2026-12-13

A _handler_ is a small piece of business logic that runs in a Kubernetes cluster instead of inside a Dataverse
plug-in, comparable to an Azure Function with an HTTP or queue trigger. Dataverse starts it from the event pipeline.
Two variants are needed:

- **Async variant.** An asynchronous step hands the execution context (target, pre- and post-images, input
  parameters, user, correlation id, depth and so on) to an endpoint and only waits for a `2xx` that says "accepted".
  The work then runs in the cluster.
- **Processing variant (synchronous).** A plug-in calls the handler, waits for its answer and continues with it: it
  sets values on the target or throws a translated error.

Both must respect the platform's two-minute limit for plug-ins as well as possible. This document describes the
architecture, the wire contract, the time budget, security, the handler and plug-in sides, risks, open questions and
a phased plan. It is based on Microsoft documentation (linked inline) and on a spike against the project's
Dynamics 365 CE 9.1 on-premises lab (section [Lab spike results](#lab-spike-results)).

## Contents

1. [Platform facts that shape the design](#platform-facts-that-shape-the-design)
2. [Lab spike results](#lab-spike-results)
3. [Architecture overview](#architecture-overview)
4. [Async variant](#async-variant)
5. [Processing variant](#processing-variant)
6. [Wire contract](#wire-contract)
7. [Time budget design](#time-budget-design)
8. [Security](#security)
9. [Handler side](#handler-side)
10. [Plug-in side](#plug-in-side)
11. [Risks](#risks)
12. [Open questions](#open-questions)
13. [Phased implementation plan and effort](#phased-implementation-plan-and-effort)
14. [References](#references)

## Platform facts that shape the design

| Topic                                    | Fact                                                                                                                                                                                                                                                                                                                                   | Source                                                                                             |
| ---------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------- |
| Time limit                               | A message operation must complete within 2 minutes, including synchronous and asynchronous plug-ins; on breach a `TimeoutException` is thrown and the operation is rolled back. Microsoft advises keeping a plug-in under 2 seconds and preferring asynchronous registration.                                                          | [Analyze plug-in performance][perf]                                                                |
| Default HTTP timeout                     | The .NET `HttpClient` default of 100 seconds is "just 20 seconds short" of the plug-in limit; set an explicit, short timeout and fail fast.                                                                                                                                                                                            | [Set timeout for external calls][timeout]                                                          |
| KeepAlive                                | Disable `KeepAlive` in plug-ins (`ConnectionClose = true`); sandbox executions are short-lived and stale persistent connections cause long hangs.                                                                                                                                                                                      | [Set KeepAlive to false][keepalive]                                                                |
| Sandbox network                          | Only HTTP and HTTPS; no loopback; **no IP addresses**, a DNS name is required; anonymous authentication is recommended.                                                                                                                                                                                                                | [Access external web services][webaccess]                                                          |
| WebHook service endpoint                 | Contract `8` in `serviceendpoint`; POSTs the `RemoteExecutionContext` as JSON; headers `x-ms-dynamics-organization`, `-entity-name`, `-request-name`, `x-ms-correlation-request-id`; synchronous and asynchronous steps supported.                                                                                                     | [Use webhooks][webhooks]                                                                           |
| WebHook authentication                   | `HttpHeader` (key/value headers), `WebhookKey` (`?code=<value>`), `HttpQueryString` (key/value query); the values cannot be read back.                                                                                                                                                                                                 | [Register a WebHook][registerwebhook]                                                              |
| WebHook timeout and retry                | Timeout 60 seconds; any non-`2xx` fails the operation, except `502`, `503`, `504`, which get exactly one more attempt. The response body is never parsed, only the status code.                                                                                                                                                        | [Use webhooks][webhooks]                                                                           |
| WebHook payload size                     | Above 256 KB the header `x-ms-dynamics-msg-size-exceeded` is sent and `ParentContext`, `InputParameters`, `PreEntityImages` and `PostEntityImages` are removed.                                                                                                                                                                        | [Use webhooks][webhooks]                                                                           |
| WebHook ports (online)                   | "Registered webhooks support only port 80 for HTTP and port 443 for HTTPS."                                                                                                                                                                                                                                                            | [Register a WebHook][registerwebhook]                                                              |
| Notification service                     | A plug-in can post its context to any service endpoint (including a WebHook) with `IServiceEndpointNotificationService.Execute(EntityReference, IExecutionContext)`; for asynchronous plug-ins the retried system job runs the whole plug-in again; `OperationId` and `OperationCreatedOn` support duplicate detection and sequencing. | [Write a custom Azure-aware plug-in][azureaware], [IServiceEndpointNotificationService][notifyapi] |
| Azure Service Bus                        | Asynchronous steps only (WebHooks also allow synchronous); standard tier messages up to 256 KB, premium up to 100 MB over AMQP.                                                                                                                                                                                                        | [Use webhooks][webhooks], [Service Bus quotas][sbquotas]                                           |
| System jobs                              | Failed jobs end in state `3`/status `31`; only `statecode`, `statuscode` and `postponeuntil` may be updated; system jobs cannot be created in code.                                                                                                                                                                                    | [Asynchronous service][asyncservice]                                                               |
| Kubernetes equivalent of Azure Functions | KEDA scales functions and plain deployments on queue triggers (Service Bus, RabbitMQ, Kafka, storage queues); KEDA does not manage HTTP triggers directly; running Functions on Kubernetes has community (best-effort) support only.                                                                                                   | [Azure Functions on Kubernetes with KEDA][funckeda]                                                |

## Lab spike results

A throw-away spike ran against the 9.1 on-premises lab on 2026-12-13: a WebHook service endpoint on a test table,
a small HTTP listener on another machine in the lab network that logged headers and bodies and answered with a
chosen status code or delay, and a throw-away net462 sandbox plug-in (strong-named, registered by Web API) that
called the listener with `HttpClient` or through `IServiceEndpointNotificationService`. All endpoints, steps,
assemblies, records and the listener were removed afterwards. No credentials, host names or ids from the lab are
reproduced here.

### Payload and headers

- The WebHook body is exactly the documented `RemoteExecutionContext` JSON (`DataContractJsonSerializer` style:
  `key`/`value` arrays, `__type` hints such as `Entity:http://schemas.microsoft.com/xrm/2011/Contracts`,
  dates as `/Date(ms)/`). An Update with one filtered column, a one-column pre-image and a full post-image was
  **8,203 bytes**; the same step registered synchronously was 7,849 bytes. Two nesting levels of `ParentContext`
  (the Web API `PATCH` arrives as `Upsert` → `Update`) make up roughly half of it.
- Headers: `x-ms-dynamics-organization`, `x-ms-dynamics-entity-name`, `x-ms-dynamics-request-name`,
  `x-ms-correlation-request-id` (equal to `CorrelationId` in the body), the configured auth header,
  `Content-Type: application/json`, `Expect: 100-continue`, `Connection: Keep-Alive`.
- `WebhookKey` produced `?code=<value>`, `HttpQueryString` produced `?k1=v1&k2=v2`, `HttpHeader` added the headers.
- The server **rejects a URL with a query string** ("Url should be a valid http/https url with no query
  parameters"); routing information must go into the path.
- Asynchronous body fields of note: `Mode: 1`, `Stage: 40`, `OperationId` equals the system job id,
  `IsInTransaction: false`, an extra post-image `AsynchronousStepPrimaryName`. `OperationCreatedOn` carried a
  `+0100` offset but the tick value was one hour off the record's `modifiedon`; it must not be used as an exact
  instant. The synchronous body had `Mode: 0`, `IsInTransaction: true` and no offset on `OperationCreatedOn`.
- On-premises the WebHook accepted an IP address URL and a non-standard port (online allows only 80 and 443).

### (a) Asynchronous WebHook step

| Case                        | Observation                                                                                                                                                                                           |
| --------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `200`                       | Record saved at t0; system job created at t0, started t0 + 6 s, delivered and succeeded t0 + 7 s. Delivery latency is the asynchronous service's polling, not the endpoint.                           |
| `500`                       | One attempt; job **Failed** (status 31) immediately, `errorcode` -2147155455, "non-success httpStatus code"; `retrycount` 0; inner fault `ExceptionRetriable: false`.                                 |
| `503`                       | Two attempts 16 ms apart (the documented single retry), then **Failed**, `errorcode` -2147155451; no later retry by the asynchronous service.                                                         |
| Connection refused          | **Failed** within 1 s, `errorcode` -2147155451, no retry.                                                                                                                                             |
| Endpoint answers after 75 s | **Failed** after exactly 60 s ("Http request timed out at client side", `errorcode` -2147155454). The listener still finished its work and wrote its `200` without noticing that the caller had gone. |

Conclusion: the built-in asynchronous WebHook path has **no useful retry**. Whatever stands behind it must accept
quickly, be highly available and be idempotent, and a reconciliation for failed jobs is needed.

### (b) Synchronous WebHook step and synchronous plug-in

| Case                                                           | Observation                                                                                                                                                                                                                                                           |
| -------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Sync WebHook, `200` / `202`                                    | Update round trip 0.16 to 0.72 s (0.17 to 0.23 s without the step).                                                                                                                                                                                                   |
| Sync WebHook, endpoint delays 10 s / 30 s                      | Update took 10.2 s / 30.2 s and succeeded.                                                                                                                                                                                                                            |
| Sync WebHook, endpoint delays 75 s                             | Update failed after **60.2 s** with `0x80050202` "The webhook call failed because the Http request timed out at client side"; the change was rolled back.                                                                                                             |
| Sync WebHook, `500`                                            | `0x80050201`, HTTP 400 to the client, rolled back.                                                                                                                                                                                                                    |
| Sync WebHook, `503`                                            | Two attempts, then `0x80050205` "failed during http post", HTTP 500 to the client.                                                                                                                                                                                    |
| Sandbox plug-in, `HttpClient` to an **IP address**             | `SecurityException` for `System.Net.WebPermission` after 0.4 s: the IP restriction applies **on-premises too**. Same for `localhost`.                                                                                                                                 |
| Sandbox plug-in, `HttpClient` to a DNS name, non-standard port | Works. First call 628 ms (cold), then 17 to 18 ms.                                                                                                                                                                                                                    |
| Sandbox plug-in, `HttpClient.Timeout` 10 s, endpoint 20 s      | `TaskCanceledException` after 10,023 ms; the plug-in caught it and could throw its own error.                                                                                                                                                                         |
| Sandbox plug-in, timeout 200 s, endpoint 150 s                 | Killed after **121 s**: `Microsoft.Crm.TimeoutException: Couldn't complete execution of the … plug-in within the 2-minute limit`, wrapped as "An unexpected error occurred from ISV code"; the plug-in's own error handling never ran. The next execution was normal. |
| Isolation mode **none**, IP address, endpoint 150 s            | Both worked: no IP restriction and no 2-minute limit for non-isolated plug-ins on-premises (the outer request ran 150 s).                                                                                                                                             |
| Plug-in → `IServiceEndpointNotificationService` → WebHook      | Returned an **empty string** (the body is ignored); `500` and the 60 s timeout surface as a catchable `FaultException<OrganizationServiceFault>`; IP address URLs work because the platform, not the sandbox, sends the request.                                      |
| `HttpClient` defaults on net462                                | Sends `Expect: 100-continue` (an extra round trip before the body); `ConnectionClose = true` produced `Connection: Close`.                                                                                                                                            |

Conclusions:

1. The processing variant **cannot** use the built-in WebHook (neither as a step nor through the notification
   service): the response body is discarded. It needs our own plug-in with `HttpClient`.
2. The sandbox kills a plug-in at 120 s without giving it a chance to translate the error; the plug-in must stop
   waiting well before that.
3. The handler cannot reliably detect that the caller gave up; a deadline must travel with the request.
4. Endpoints must be addressed by DNS name from sandboxed plug-ins, on-premises as well.

## Architecture overview

```mermaid
flowchart LR
  subgraph DV[Dataverse online or 9.1 on-premises]
    OP[Message operation] --> SP[Sync plug-in<br/>HandlerPluginBase]
    OP --> AS[Async service]
    AS --> WH[Built-in WebHook step<br/>async]
    AS --> AP[Async plug-in<br/>HandlerPluginBase]
    SP -. outbox row .-> OB[(Handler request table)]
    OB --> AS
  end
  subgraph K8S[Kubernetes cluster]
    IN[Ingress / TLS<br/>network policy] --> GW[Handler gateway<br/>verify, dedupe, enqueue]
    IN --> SH[Sync handler pods<br/>min replicas >= 2]
    GW --> Q[(Broker<br/>RabbitMQ quorum queues)]
    Q --> WK[Async worker pods<br/>KEDA scaled]
    Q --> DLQ[(Dead letter)]
    GW --> ID[(Idempotency store)]
    WK --> ID
  end
  SP -- POST process, deadline --> IN
  WH -- POST RemoteExecutionContext --> IN
  AP -- POST signed envelope --> IN
  WK -- callback: Update / Execute --> DV
  SH -- optional read --> DV
  WK -. OpenTelemetry .-> OT[Collector]
  SH -. OpenTelemetry .-> OT
  GW -. OpenTelemetry .-> OT
```

- **Ingress** terminates TLS and is the only entry. Online it must be public (443); on-premises it is an internal
  DNS name the CRM servers resolve.
- **Handler gateway** (one deployment per cluster, or per handler application): authenticates, validates the
  envelope, drops duplicates, persists to the broker and answers `202`. It never runs business logic, so it answers
  in milliseconds and the 60 s WebHook timeout is irrelevant.
- **Async workers** consume the broker, run the handler with retries and back-off, write results back to Dataverse
  and dead-letter poison messages.
- **Sync handlers** are plain HTTP services that answer the processing variant directly. They are always warm.
- **Callbacks** go through the existing `D365Tools.Connection` profiles as an application user (online) or a service
  account with Windows authentication (on-premises, [ADR 0053](../adr/0053-on-premises-windows-authentication-over-web-api.md)).

## Async variant

There are two entry options. Both produce the same body format (the platform `RemoteExecutionContext` JSON), so the
gateway and workers handle them with one parser.

### A1: built-in WebHook step (default, no plug-in code)

```mermaid
sequenceDiagram
  autonumber
  participant U as User / API
  participant DV as Dataverse core
  participant AS as Async service
  participant GW as Handler gateway
  participant Q as Broker
  participant W as Worker
  U->>DV: Update account
  DV-->>U: 200 (committed)
  DV->>AS: system job (context serialized)
  AS->>GW: POST /h/{handler} RemoteExecutionContext + auth header
  GW->>GW: verify key, size, idempotency key
  GW->>Q: publish (persistent, confirm)
  GW-->>AS: 202 Accepted
  AS->>AS: job Succeeded (auto-delete)
  Q->>W: deliver
  W->>W: map to typed context, run handler
  W->>DV: callback (Update with If-Match / Execute)
  W->>Q: ack (or nack -> retry -> dead letter)
```

Use A1 when the full context is acceptable (well under 256 KB), a static secret header over HTTPS is acceptable,
and no shaping of the payload is needed. It needs no assembly and works on 9.1 on-premises and online. The step,
its images and the endpoint are declared in code and registered by the CLI (see
[Registration as code](#registration-as-code)).

### A2: own asynchronous plug-in

An asynchronous step of a `HandlerPluginBase` plug-in builds and signs the envelope itself. Use A2 when any of these
holds: an HMAC signature or an Entra token is required, the payload must be trimmed (columns, no `ParentContext`) or
replaced by a reference, the endpoint is chosen at run time, or additional data (shared variables, configuration)
must be added. A2 still only waits for `202`; on a non-`2xx` it throws, so the system job fails visibly. A2 costs a
sandbox execution per event and the plug-in assembly.

### Delivery guarantees and reconciliation

Both options are **at most once from Dataverse's side**: the spike showed that a failed or timed-out POST is not
retried (except one immediate retry on `502` to `504`). Therefore:

- The gateway must be highly available (at least two replicas across nodes, `PodDisruptionBudget`, rolling updates)
  and answer in well under a second.
- A **reconciler** (CronJob, per handler application) queries failed system jobs owned by the handler's steps
  (`asyncoperation` with `statuscode eq 31` and `_owningextensionid_value` of the step, as documented in
  [Register a WebHook][registerwebhook]), rebuilds a reference envelope from `regardingobjectid` and the current
  record, publishes it, and deletes the job. The handler therefore must accept reference envelopes (current state
  instead of the historic images) for every async handler, which is also the large-payload strategy.
- The gateway may accept a message that the platform then counts as failed (timeout after acceptance is impossible
  with a fast gateway, but a lost response is not). Idempotency makes the duplicate harmless.

## Processing variant

```mermaid
sequenceDiagram
  autonumber
  participant U as User
  participant DV as Dataverse core
  participant P as Sync plug-in (sandbox)
  participant H as Sync handler pod
  U->>DV: Create / Update
  DV->>P: Execute (PreOperation)
  P->>P: t0 = start, checks, build envelope
  P->>P: timeout = min(step budget, limit - elapsed) - reserve
  P->>H: POST /p/{handler} envelope, x-d365t-deadline, x-d365t-timeout-ms, signature
  H->>H: CancellationToken = remaining - handler reserve
  alt result in time
    H-->>P: 200 {set: {...}} or 422 {errors: [...]}
    P->>P: apply declared columns to Target / throw translated error
    P-->>DV: done
    DV-->>U: saved (or translated error)
  else timeout or 5xx
    P->>P: on-timeout behaviour (fail / fall back to async / defer)
    P-->>DV: translated error or continue without result
  end
```

- Typical registration: PreValidation or PreOperation, synchronous, so the plug-in can change the target in the same
  transaction. PostOperation synchronous is allowed when the handler only validates or the plug-in writes extra
  records.
- The plug-in never retries a request that may have reached the handler; it only retries a connection that failed
  before the request was sent, and only if the remaining budget allows a full second attempt.
- Microsoft's guidance is to keep synchronous plug-ins under 2 seconds and to use synchronous external calls for
  **reading** information, not for pushing updates, because a later rollback leaves the external system out of sync
  ([Write a custom Azure-aware plug-in][azureaware]). The processing variant follows this: a sync handler computes
  and returns values; it does not change external state unless that change is idempotent and compensable.
- **Custom API as an alternative entry.** When a handler is needed outside a record event (a button, a flow, an
  integration), a [custom API][customapi] whose main-operation plug-in derives from `HandlerPluginBase` exposes it
  as a Dataverse message: request parameters become `InputParameters` in the envelope, the handler's `set` values
  become response properties. The same budget rules apply; callers get translated errors as for any message.

## Wire contract

### Principles

- **One body format: the platform's `RemoteExecutionContext` JSON.** The built-in WebHook sends it, our plug-ins
  send it, and handlers parse it with `DataContractJsonSerializer` into `Microsoft.Xrm.Sdk.RemoteExecutionContext`
  on .NET 11 (the SDK type of `Microsoft.PowerPlatform.Dataverse.Client`). On net462 the same serializer is part of
  the framework, so the plug-in needs no extra assembly. This makes A1 and A2 indistinguishable to a handler.
- **Our metadata travels in headers**, versioned by `x-d365t-spec`. A request without `x-d365t-spec` is a platform
  WebHook request (spec `webhook`).
- **Early-bound friendly.** The handler SDK converts `Target`, images and entity-typed input parameters with
  `ToEntity<T>()` into the generated early-bound classes of the handler project; handler code never sees the
  key/value arrays.
- **Responses are our own small JSON**, because only our plug-ins read them.

### Request headers

| Header                        | Set by             | Meaning                                                                                                                                     |
| ----------------------------- | ------------------ | ------------------------------------------------------------------------------------------------------------------------------------------- |
| `x-d365t-spec`                | plug-in            | Contract version, `1`. Unknown major version → `400`.                                                                                       |
| `x-d365t-kind`                | plug-in            | `async`, `process` or `reference` (body is a reference envelope, see below).                                                                |
| `x-d365t-handler`             | plug-in            | Handler name, also the path segment `/p/{handler}` or `/h/{handler}`; the WebHook path carries it for A1.                                   |
| `x-d365t-idempotency-key`     | plug-in            | See [Idempotency](#idempotency); the gateway derives it for A1.                                                                             |
| `x-d365t-deadline`            | plug-in (sync)     | Absolute UTC instant (ISO 8601 with milliseconds) at which the plug-in stops waiting. Informational (clock skew).                           |
| `x-d365t-timeout-ms`          | plug-in (sync)     | Remaining milliseconds at send time. Authoritative: the handler counts from receipt.                                                        |
| `x-d365t-timestamp`           | plug-in            | Unix seconds when signed.                                                                                                                   |
| `x-d365t-signature`           | plug-in            | `v1=<base64 HMAC-SHA256>`, see [Authentication](#authentication).                                                                           |
| `traceparent`                 | plug-in            | W3C trace context; trace id = `CorrelationId` as 32 hex digits, so A1 (which only has `x-ms-correlation-request-id`) yields the same trace. |
| `x-ms-correlation-request-id` | platform / plug-in | Correlation id; the plug-in sets it too, so logs look the same for A1 and A2.                                                               |

### Mapping from `IPluginExecutionContext`

The plug-in fills a `RemoteExecutionContext` from its context; the handler SDK exposes a typed view:

| Handler SDK property (`HandlerContext<TTarget>`) | Source                                                                                    |
| ------------------------------------------------ | ----------------------------------------------------------------------------------------- |
| `Message`, `Stage`, `Mode`, `Depth`              | `MessageName`, `Stage`, `Mode`, `Depth`                                                   |
| `Table`, `RecordId`                              | `PrimaryEntityName`, `PrimaryEntityId`                                                    |
| `Target` (`TTarget`) / `TargetReference`         | `InputParameters["Target"]` as `Entity` or `EntityReference`                              |
| `PreImage<T>(name)`, `PostImage<T>(name)`        | `PreEntityImages`, `PostEntityImages` by alias (the registered image names)               |
| `Input<T>(name)`                                 | other `InputParameters` (custom API request parameters, `ColumnSet`, …)                   |
| `SharedVariables`                                | `SharedVariables` (string, number, bool, guid values only; others dropped by the plug-in) |
| `UserId`, `InitiatingUserId`, `BusinessUnitId`   | same names                                                                                |
| `OrganizationId`, `OrganizationName`             | same names                                                                                |
| `CorrelationId`, `OperationId`, `RequestId`      | same names                                                                                |
| `StepId`                                         | `OwningExtension.Id`                                                                      |
| `IsInTransaction`, `IsolationMode`               | same names                                                                                |
| `Parent`                                         | `ParentContext`, only when the step asks for it (A1 always sends it)                      |

The handler checks its expected registration with the same rules as plug-ins (message, table, stage, mode, images)
and fails with `handler.expect.*` keys; a wrong registration is a configuration error, not a retryable one.

### Reference envelope (large payloads and reconciliation)

When the serialized context would exceed the limit, the plug-in sends `x-d365t-kind: reference` and a reduced
`RemoteExecutionContext`: message, ids, users, correlation, stage, mode and `Target` as an `EntityReference`, but no
images and no parent. The handler SDK then loads the current row with the declared columns through its Dataverse
connection before calling the handler (`HandlerContext.IsReference` tells the handler that images reflect the current
state, not the event's). Platform WebHook requests with `x-ms-dynamics-msg-size-exceeded` are handled the same way.

### Size limits and strategies

| Path         | Limit                                                                                                         | Strategy                                                                                                                                                                                                |
| ------------ | ------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| A1 WebHook   | 256 KB, then images and input parameters are dropped by the platform                                          | Filtering attributes and image columns declared narrowly; the SDK falls back to reference mode.                                                                                                         |
| A2 / process | Our own limit: 256 KB by default (same as WebHook and standard Service Bus), configurable per step up to 1 MB | Send only changed target attributes (the target already contains only those) and declared image columns; drop `ParentContext`, `FormattedValues` and unsupported shared variables; then reference mode. |
| Broker       | RabbitMQ default maximum message size is far above this; Service Bus standard 256 KB                          | The gateway rejects (`413`) what the broker cannot take; the plug-in never sends more than its limit.                                                                                                   |
| Response     | 64 KB by default                                                                                              | Handlers return only values to apply and error keys, never records.                                                                                                                                     |

### Response contract (processing variant)

```json
{
  "spec": 1,
  "outcome": "ok",
  "set": {
    "__type": "Entity:http://schemas.microsoft.com/xrm/2011/Contracts",
    "LogicalName": "account",
    "Attributes": [
      {
        "key": "creditlimit",
        "value": {
          "__type": "Money:http://schemas.microsoft.com/xrm/2011/Contracts",
          "Value": 5000
        }
      }
    ]
  },
  "sharedVariables": { "creditCheck.score": 712 },
  "errors": [],
  "telemetry": { "handlerMs": 84, "handlerVersion": "1.4.2" }
}
```

- `outcome`: `ok` (apply `set`), `rejected` (business error: throw `errors[0]` translated, HTTP `422`), `deferred`
  (the handler accepted the work and will write back later, HTTP `202`).
- `set` uses the platform's entity JSON, so the plug-in deserializes it with the same serializer into an `Entity` and
  copies **only the columns declared in the registration** (`ApplyColumns`) to the target. Anything else is ignored
  and traced. The handler SDK builds it from an early-bound object (`Result.Set(new Account { CreditLimit = … })`).
- `errors`: `[{ "key": "creditcheck.limitExceeded", "args": { "limit": 5000 } }]`. Keys follow
  [ADR 0016](../adr/0016-error-keys.md) and [ADR 0029](../adr/0029-i18n-runtime-behaviour.md). The plug-in turns the
  first error into a `D365Exception` so the existing `PluginErrorMapper` produces `text (code)` in the initiating
  user's language. Keys must exist in the plug-in's catalog (generated from the same i18n files the handler project
  uses); an unknown key becomes `handler.rejected` with the key as an argument, never a raw handler text.
- `telemetry` is traced (no personal data) and lets the plug-in compute network overhead.
- HTTP status mapping: `200` ok, `202` deferred / async accepted, `400` contract error, `401`/`403` authentication
  (configuration error, no retry), `409` duplicate in progress, `413` too large, `422` rejected, `429`/`503`
  overloaded, `504` handler deadline exceeded.

### When to use the built-in WebHook vs. our own plug-in

| Need                                                             | Built-in WebHook (A1)  | Own plug-in (A2 / process) |
| ---------------------------------------------------------------- | ---------------------- | -------------------------- |
| Fire-and-forget, full context fine, static key acceptable        | **Yes**                | possible                   |
| Result back into the transaction (set values, translated errors) | No (body ignored)      | **Yes**                    |
| Signature, timestamp, replay protection, Entra token             | No                     | **Yes**                    |
| Payload trimming / reference instead of payload                  | No (only above 256 KB) | **Yes**                    |
| Deadline propagation, time budget, own on-timeout behaviour      | No (fixed 60 s)        | **Yes**                    |
| No assembly, no sandbox execution cost                           | **Yes**                | No                         |
| Endpoint by IP address on-premises                               | Yes (platform sends)   | No (sandbox)               |

## Time budget design

### Budget computation in the plug-in

```text
t0              = Stopwatch at the very start of PluginBase.Execute (before services are built)
limit           = 120 s  (platform; per sandboxed plug-in execution, see spike)
platformMargin  = 10 s   (sandbox recycling, serialization, other sync steps after this one)
stepBudget      = from the registration attribute (default 8 s for process, 5 s for async accept)
reserve         = from the registration attribute (default 1.5 s) for response parsing, applying values, tracing
available       = min(stepBudget, limit - platformMargin - elapsed(t0))
httpTimeout     = available - reserve
if httpTimeout < minimumCall (default 500 ms) -> do not call; apply on-timeout behaviour
```

- Hard upper bound enforced by analyzer: `stepBudget <= 100 s`, `reserve >= 500 ms`, `reserve < stepBudget`.
  Recommended for synchronous steps: `stepBudget <= 10 s`. These numbers keep the plug-in well before the 121 s at
  which the spike's sandbox killed the plug-in without letting it translate the error.
- Elapsed time is measured from plug-in start. The platform's limit counts the whole message operation
  ([Analyze plug-in performance][perf]); a plug-in cannot see time spent before it, so the platform margin covers
  earlier synchronous steps. `OperationCreatedOn` was not reliable enough in the spike (offset quirk) to be used.
- `HttpClient.Timeout = httpTimeout`, plus a `CancellationTokenSource(httpTimeout)` for the read of the body, so a
  slow response body cannot extend the wait.

### Deadline propagation and handler cancellation

- The plug-in sends `x-d365t-timeout-ms = httpTimeout` and `x-d365t-deadline = utcNow + httpTimeout`.
- The handler SDK starts a `CancellationTokenSource` on receipt with
  `timeout-ms - handlerReserve` (default 250 ms for serialization and network) and passes the token to the handler
  and to Dataverse or HTTP calls the handler makes. A handler that sees cancellation returns `504` quickly; the SDK
  stops waiting for the handler and returns `504` itself if the handler ignores the token.
- If the remaining time on receipt is already below a minimum (default 200 ms), the SDK answers `504` without
  running the handler.
- The absolute deadline is logged only; it is not used for decisions because clocks between Dataverse and the
  cluster may differ.

### On-timeout behaviour (per step)

| Behaviour         | What the plug-in does                                                                                                                                                                                                                                                  | When to use                                                     |
| ----------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------- |
| `Fail` (default)  | Throws `handler.timeout` (or `handler.unavailable` for connection errors and `5xx`), translated, with the correlation id. The operation is rolled back.                                                                                                                | The result is mandatory (validation, required computed values). |
| `FallBackToAsync` | Writes a **handler request** row (outbox table, see below) with the reference envelope and lets the operation continue without the values. An asynchronous WebHook step on that table sends it to the gateway; the handler writes the result back to the record later. | The values are useful but not required for saving.              |
| `Defer`           | Same outbox write, but immediately, without calling the sync handler first. The handler answers through the callback. Equivalent to the async variant with transactional consistency.                                                                                  | Known long work; the user only needs "accepted".                |
| `Ignore`          | Traces a warning and continues.                                                                                                                                                                                                                                        | Optional enrichment.                                            |

The **outbox table** (`d365t_handlerrequest`, shipped in a small managed solution) holds handler name, idempotency
key, the reference envelope, status and a lookup-free regarding reference (table name and id). Because the plug-in
creates the row inside the transaction, it disappears on rollback: the request is sent only if the business change
commits. The handler marks the row done (or the reconciler retries it), and a bulk-delete job removes old rows.

### Connections, retries and cold starts

- Plug-in side: one `HttpClient` per execution with `ConnectionClose = true` and `ExpectContinue = false` (the spike
  saw `Expect: 100-continue` by default), following [Set KeepAlive to false][keepalive]. No static client: the
  stateless plug-in rule and the sandbox's recycled connections make reuse unreliable; the measured warm call costs
  17 ms, the cold one 628 ms, which is inside any sensible budget.
- No retries in the plug-in except a connect failure (no byte sent) when `available >= 2 × expected call time`.
- Sync handlers never scale to zero: `minReplicas >= 2`, readiness probe only after warm-up (JIT, connection to
  Dataverse when the handler needs it, early-bound metadata loaded), `startupProbe` for slow starts,
  `PodDisruptionBudget`. Ready-to-run or native AOT images reduce start time where the handler's dependencies allow.
- Gateway and sync handlers run with CPU requests that avoid throttling during bursts; HPA on CPU and request rate.

### Measurement

- The plug-in traces `elapsedBeforeCallMs`, `httpMs`, `handlerMs` (from the response), `applyMs`, outcome, status and
  budget, and writes the same as telemetry through `IPluginLog` (Application Insights online).
- The handler SDK records histograms per handler (`handler.duration`, `handler.queue.wait`, `handler.deadline.remaining`)
  and counters for timeouts, rejections and duplicates through OpenTelemetry.
- A live test suite measures budgets in the lab (see the plan) and fails when the 95th percentile of a reference
  handler exceeds its budget.

## Security

### Authentication

| Option                                     | Where                                    | Notes                                                                                                                                                                                                                                                                                                                                                             |
| ------------------------------------------ | ---------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **HMAC-SHA256** (default for own plug-ins) | A2, process, online and on-premises      | `signature = HMAC(key, "v1\n" + timestamp + "\n" + method + "\n" + path + "\n" + idempotencyKey + "\n" + SHA-256(body))`. Handler accepts a timestamp within ±300 s and remembers seen idempotency keys for the window (replay protection). Two active keys for rotation. Pure net462 code (`System.Security.Cryptography.HMACSHA256`).                           |
| WebHook header key                         | A1                                       | Static secret header (`HttpHeader`) over HTTPS, compared in constant time; two accepted keys for rotation. No replay protection, so A1 relies on idempotency and on the network policy. `WebhookKey`/`HttpQueryString` are not used: query strings end up in access logs.                                                                                         |
| Entra ID client credentials                | Online only                              | The plug-in gets a token with the Power Platform managed identity for plug-ins ([Set up managed identity for plug-ins][managedidentity]) and sends `Authorization: Bearer`; the handler validates like the hosted MCP server ([ADR 0048](../adr/0048-hosted-mcp-server-over-http.md)). Adds latency for token acquisition; combined with HMAC only when required. |
| mTLS                                       | Cluster internal, ingress where possible | Sandboxed plug-ins cannot present client certificates; mTLS is used between ingress, gateway, workers and broker (service mesh or cert-manager), not from Dataverse.                                                                                                                                                                                              |

The HMAC key reaches the plug-in through the step's **secure configuration** (readable only by system
administrators and not part of solution exports). The CLI sets it per environment from a secret reference
(`env:NAME` or Key Vault) at registration time; it is never in the repository or the manifest. The WebHook auth value
is set the same way (`authvalue`, which the platform does not return).

### Secrets in the cluster

- Handler applications read secrets only from environment variables populated from Kubernetes secrets, which come
  from Key Vault (Secrets Store CSI driver or External Secrets) in Azure and from the cluster's secret store
  on-premises. The existing `ISecretResolver` pattern (`env:NAME`) of `D365Tools.Connection` is reused; keyring
  references are refused in hosted mode, as in the hosted MCP server.
- In AKS the Dataverse callback uses workload identity (federated credential) instead of a client secret.
- OpenTofu creates no secret values ([ADR 0047](../adr/0047-container-image-and-infrastructure.md)).

### Data protection and logging

- No personal data in logs or telemetry: the SDK logs ids, handler names, outcome, durations, sizes and error keys,
  never attribute values, images or names. Request bodies are never logged; a debug capture mode writes redacted
  bodies (only keys and types) and is off in every environment except local development.
- Bodies in the broker and in the dead-letter queue contain personal data: broker storage is encrypted, access is
  limited to the handler application's service account, and dead-lettered messages have a retention limit
  (default 14 days).

### Network

- Kubernetes `NetworkPolicy`: default deny; ingress controller → gateway and sync handlers only; gateway → broker and
  idempotency store; workers → broker, store, Dataverse egress and the OpenTelemetry collector.
- Online: public ingress restricted by IP allow list to the Power Platform service tag ranges
  ([Access external web services][webaccess] lists the `PowerPlatformPlex` tag requirement), WAF in front.
- On-premises: internal ingress with a DNS name (sandboxed plug-ins cannot use IP addresses), TLS from the internal CA.
- Request size limits at ingress and in the SDK (`413`), rate limits per handler (`429`).

### Idempotency

- Key: `SHA-256(stepId | operationId | primaryEntityId | messageName | stage)` as hex. For A1 the gateway computes it
  from the body (`OwningExtension.Id`, `OperationId`, …). `OperationId` is the system job id for asynchronous steps,
  which stays the same if a job is retried, and the request id for synchronous ones. For handlers that need ordering
  per record, the post-image includes `versionnumber` (row version) and the handler compares it with the last
  processed version.
- Store: a small key-value table with TTL (default 48 h). Default implementation PostgreSQL (one table, `INSERT … ON
CONFLICT`), Redis as an option; in-memory only for local development.
- States `received`, `processing` (with lease), `done` (with the stored response for the processing variant, so a
  replay gets the same answer), `failed`. A duplicate during `processing` gets `409`, after `done` the stored result.

### Poison handling and dead letter

- Workers retry with exponential back-off (default 5 attempts: 10 s, 30 s, 2 min, 10 min, 30 min) using delayed
  redelivery; non-retryable errors (contract, authentication, `handler.expect.*`, business rejections) go to dead
  letter immediately.
- Dead-letter queue per handler; alert on any message; `dvt handler dlq list|show|replay|purge` (redacted view) for
  operators. Replay re-reads the current record (reference mode) by default.

## Handler side

### .NET handler SDK

- Packages (MIT): `D365Tools.Handlers.Abstractions` (context, result, attributes; netstandard2.0 + net11.0),
  `D365Tools.Handlers.Hosting` (ASP.NET Core minimal API host, gateway, worker host, idempotency, OpenTelemetry;
  net11.0), `D365Tools.Handlers.RabbitMq` and later `D365Tools.Handlers.ServiceBus` (broker adapters behind
  `IHandlerQueue`), `D365Tools.Testing.Handlers` (fakes).
- A handler is a class, entry points stay thin and delegate to services, as for Azure components:

```csharp
[Handler("credit-check", HandlerMode.Processing)]
[ExpectStep(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PreOperation)]
public sealed class CreditCheckHandler(ICreditService credit) : ProcessingHandler<Account>
{
    protected override async Task<HandlerResult> HandleAsync(HandlerContext<Account> context, CancellationToken cancellationToken)
    {
        var limit = await credit.LimitForAsync(context.Target.Id, cancellationToken);
        return limit is null
            ? HandlerResult.Reject(CreditCheckErrors.NoRating())
            : HandlerResult.Set(new Account { CreditLimit = new Money(limit.Value) });
    }
}
```

- Async handlers derive from `AsyncHandler<T>` and return `Done`, `Retry(reason)` or `Reject(error)`; the host maps
  them to ack, delayed redelivery or dead letter.
- One host process can contain several handlers; a deployment is one handler application. The host maps
  `/p/{handler}` (sync), `/h/{handler}` (async accept, gateway mode) and runs the worker loop (worker mode). Mode is
  chosen by configuration so the same image runs as gateway, worker or sync handler.
- Same rules as the rest of the project: errors and texts only through i18n keys and generated catalogs, early-bound
  types only, structured logging through a project logging interface with the correlation id, analyzers as errors.

### Calling back into Dataverse

- Connection through `D365Tools.Connection` profiles: online app-only (workload identity, managed identity, client
  secret via `env:`), on-premises `windows` kind (ADR 0053) with a dedicated service account. One connection per
  process, created at start (readiness waits for it).
- Runs as an application user / service account with a narrow security role. Optional impersonation of
  `InitiatingUserId` (caller id) per handler when the result must respect the user's permissions; requires the
  "act on behalf of another user" privilege and is off by default.
- Write-backs use optimistic concurrency (`If-Match` / `ConcurrencyBehavior.IfRowVersionMatches`) with the row version
  from the post-image when the handler must not overwrite newer changes; otherwise they set only the handler's own
  columns.
- Write-backs trigger plug-ins again; the SDK sets a shared-variable marker
  (`d365t.handler=<name>`) through a tag on the request so `NotReentrant()`-style checks can skip re-triggering.

### Handler registration as code

The handler side declares what it expects (`[Handler]`, `[ExpectStep]`, images by name). The plug-in side declares
what it sends (see [Registration as code](#registration-as-code)). The CLI cross-checks both manifests: every
plug-in or WebHook step that names a handler must match a handler with the same message, table, stage, mode and
images. This is a manifest check, not an analyzer, because the two sides are different assemblies.

### Testing

- `D365Tools.Testing.Handlers`: `HandlerContextBuilder` (built on the existing `PluginContextBuilder`, so the same
  test data serves plug-in and handler tests), `HandlerRunner` (runs a handler in memory with a fake deadline and
  cancellation), and a `RemoteExecutionContext` JSON writer that produces the exact platform format, including the
  quirks captured in the spike. Golden files from the lab capture become contract tests.
- The in-memory organization service of `D365Tools.Testing.Data` serves callbacks.
- Integration tests run the real host on the ASP.NET Core test server (as for the hosted MCP server) with a fake
  broker; a RabbitMQ container test runs nightly.
- Live tests in the lab register a WebHook and a handler plug-in on a test table and check payload, budget, timeout
  behaviour and callbacks end to end.

### Scaling

| Workload      | Mechanism                                                                            | Reason                                                                                                                                                                                                              |
| ------------- | ------------------------------------------------------------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Sync handlers | Deployment + HPA (CPU, requests per second via metrics), `minReplicas >= 2`          | Must be warm; scale-to-zero would put the cold start into the user's save. The KEDA HTTP add-on adds an interceptor hop and was still beta at the time of writing; Knative's activator also introduces cold starts. |
| Gateway       | Deployment + HPA, `minReplicas >= 2`                                                 | Availability is everything because Dataverse does not retry.                                                                                                                                                        |
| Async workers | KEDA `ScaledObject` with the RabbitMQ (or Service Bus) scaler, scale to zero allowed | Queue length is the right signal; KEDA is the documented Kubernetes equivalent of the Functions scale controller ([Azure Functions on Kubernetes with KEDA][funckeda]).                                             |

**Broker choice: RabbitMQ** (quorum queues, dead-letter exchanges, delayed redelivery via a retry exchange with
TTL, mature KEDA scaler, Helm charts, runs the same on-premises and in Azure). Considered:

- Azure Service Bus: excellent and Dataverse can even post to it natively (asynchronous only), but it is Azure-only;
  kept as an adapter for Azure-hosted clusters, not as the default, because the lab and on-premises customers have no
  Azure dependency.
- NATS JetStream: lightweight and fast, KEDA scaler exists, but fewer operators know it and dead-letter handling is
  less explicit.
- Kafka: ordering and replay are strong, but it is heavy for this load.

**Runtime choice: plain ASP.NET Core containers plus KEDA**, not Dapr or Knative. Dapr's pub/sub abstraction would
let the broker change without code, but adds a sidecar per pod and its own control plane; our `IHandlerQueue`
interface gives the same portability with less to operate. Knative Serving is attractive for HTTP scale-to-zero,
which we deliberately do not want for sync handlers. Azure Functions containers on KEDA have only community support.

### Deployment

- Image per handler application, built like the MCP host ([ADR 0047](../adr/0047-container-image-and-infrastructure.md)):
  multi-stage, `aspnet:11.0-azurelinux3.0-distroless` pinned by digest, non-root, read-only root file system,
  `/healthz` and `/readyz`, SBOM label.
- **One generic Helm chart** (`d365tools-handler`) in the repository with values for mode (gateway, worker, sync),
  replicas, HPA or KEDA trigger, secret references, network policy, PDB and probes. Helm is chosen over Kustomize
  because one chart serves many handler applications with different values and is installable by OpenTofu
  (`helm_release`). Kustomize overlays remain possible for teams that render the chart.
- OpenTofu modules for AKS (cluster add-ons: KEDA, ingress, cert-manager, External Secrets), Key Vault and the
  workload identity; on-premises clusters get the chart only. `plan` only, `apply` with explicit approval.
- The registration (steps, WebHook endpoints, secure configuration) is part of the Dataverse deployment, not the
  cluster deployment, and is driven by the manifest.

### Local development

- Inner loop: `dotnet run` of the handler host with an in-memory queue and idempotency store;
  `dvt handler invoke <handler> --capture <file>` replays captured platform payloads (golden files) with a chosen
  deadline.
- Cluster loop: **kind** with the Podman provider (Linux first; Fedora hosts use Podman) plus a script that installs
  KEDA, RabbitMQ and the chart; k3d is an alternative on Docker hosts.
- Lab end to end: the CRM servers must reach the cluster by DNS name. The spike found that the lab host blocks
  inbound traffic from the lab network, so either the host firewall is opened for one port or the dev cluster runs
  inside the lab network (open question).

### Observability

- OpenTelemetry traces, metrics and logs from gateway, workers and sync handlers to a collector (Azure Monitor
  exporter in Azure, OTLP to the on-premises stack otherwise).
- One trace per Dataverse operation: trace id derived from `CorrelationId`, which the platform also writes into its
  own telemetry and system jobs; spans for gateway accept, queue wait, handler run and callback. The plug-in's
  Application Insights telemetry (online) carries the same correlation id.
- Dashboards per handler: rate, errors, duration percentiles against budget, queue depth, dead-letter count, failed
  system jobs found by the reconciler.

## Plug-in side

### Runtime additions (net462-compatible, source package)

All plug-in additions live in the existing `D365Tools.Runtime.Plugins` shared items / source package
([ADR 0037](../adr/0037-plugin-runtime-and-test-library-tfms.md), [ADR 0051](../adr/0051-packaging-nuget-npm-and-dotnet-new-template.md)), so plug-ins
stay single assemblies without ILMerge or plug-in packages:

- `HandlerPluginBase<TTarget>` (derives from `PluginBase`): budget clock, envelope building, call, response mapping,
  on-timeout behaviour, outbox write. Override points: `Prepare` (add shared variables, decide to skip),
  `Apply(HandlerResponse<TTarget>)` (default: copy declared columns to the target or update the record).
- `HandlerBudget` (pure, unit-testable): elapsed, available and HTTP timeout with the rules above.
- `HandlerEnvelopeWriter`: copies the plug-in context into a `RemoteExecutionContext`, trims it and serializes it with
  `DataContractJsonSerializer` (framework assembly `System.Runtime.Serialization`; no Newtonsoft, no System.Text.Json).
- `HandlerSigner`: HMAC-SHA256 as specified.
- `HandlerHttpTransport` behind `IHandlerTransport` (so tests use a fake): `HttpClient` with
  `ConnectionClose`, `ExpectContinue = false`, timeout and cancellation; maps exceptions to `handler.timeout`,
  `handler.unavailable`, `handler.configuration`.
- New runtime text keys: `handler.timeout`, `handler.unavailable`, `handler.rejected`, `handler.configuration`,
  `handler.responseInvalid`, `handler.payloadTooLarge`, `handler.expect.*` (handler side).

### Registration as code

```csharp
[PluginStep(PluginMessage.Update, Account.EntityLogicalName, PluginStage.PreOperation,
    FilteringAttributes = new[] { Account.Fields.Revenue })]
[PluginImage("pre", PluginImageType.Pre, Account.Fields.Revenue, Account.Fields.CreditLimit)]
[HandlerCall("credit-check", HandlerMode.Processing, EndpointKey = "risk",
    BudgetMilliseconds = 8000, ReserveMilliseconds = 1500, OnTimeout = HandlerTimeoutBehavior.Fail,
    ApplyColumns = new[] { Account.Fields.CreditLimit })]
public sealed partial class CreditCheckPlugin : HandlerPluginBase<Account>
{
}

[HandlerWebhook("order-export", PluginMessage.Update, SalesOrder.EntityLogicalName, EndpointKey = "orders",
    FilteringAttributes = new[] { SalesOrder.Fields.StateCode }, AsyncAutoDelete = true)]
[PluginImage("post", PluginImageType.Post, SalesOrder.Fields.OrderNumber, SalesOrder.Fields.VersionNumber,
    Step = "order-export")]
internal static class WebhookSteps
{
}
```

- `[HandlerCall]` turns a plug-in step into a handler step; the source generator (ADR 0052) emits the budget and
  behaviour constants, so nothing is parsed at run time.
- `[HandlerWebhook]` declares an A1 WebHook step without plug-in code; the manifest gets a `serviceEndpoints` section
  (name, contract `WebHook`, auth kind `HttpHeader`, endpoint key) and WebHook steps with images. This raises the
  manifest format to version 2.
- `EndpointKey` is resolved per environment at registration time (base URL, auth kind, secret reference), like
  `RunAsUserKey` in [ADR 0041](../adr/0041-plugin-registration-attributes-and-manifest.md). The generated
  per-environment file (`handlers.<environment>.json`) holds URLs and secret **references**, never values. The CLI
  writes the endpoint URL (`<base>/h/<handler>` or `<base>/p/<handler>`), the WebHook auth value and the step's
  secure configuration (HMAC key) from the references.
- Reserved analyzer ids (next free after D365T015): **D365T016** `[HandlerCall]` needs a `HandlerPluginBase`
  partial class; **D365T017** processing mode needs a synchronous step, async mode an asynchronous one;
  **D365T018** budget and reserve outside the allowed range; **D365T019** `ApplyColumns` only with processing mode
  in PreValidation or PreOperation (otherwise use write-back); **D365T020** `FallBackToAsync` or `Defer` needs the
  outbox table and an `EndpointKey` for the async path; **D365T021** `[HandlerWebhook]` on a message or stage the
  WebHook cannot serve, or with images on messages without images; **D365T022** handler names must be kebab-case and
  unique per assembly; **D365T023** a handler class without `[ExpectStep]`; **D365T024** reserved.

### Sandbox vs. isolation none (9.1 on-premises)

| Aspect              | Sandbox (isolation 2)                                    | None (isolation 1)                                              |
| ------------------- | -------------------------------------------------------- | --------------------------------------------------------------- |
| Available online    | Yes (only option)                                        | No                                                              |
| Endpoint address    | DNS name only (verified on-premises)                     | Anything                                                        |
| Time limit          | 120 s, plug-in killed, error not translatable (verified) | No plug-in limit (verified 150 s); outer request timeouts apply |
| Registration rights | System administrator                                     | Deployment administrator                                        |
| Recommendation      | **Always**; same code for online and on-premises         | Not supported by the project; budget rules still apply          |

The design never depends on isolation none. Its absence of a hard limit is not a reason to wait longer: the user is
still waiting on a synchronous save.

## Risks

| Risk                                                                                                                  | Mitigation                                                                                                                               |
| --------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------- |
| Built-in WebHook has no retry; a gateway outage loses events (spike: failed job, no retry).                           | Highly available gateway, alert on failed jobs, reconciler replays from current state.                                                   |
| `DataContractJsonSerializer` of `RemoteExecutionContext` in the sandbox (partial trust) may fail or need known types. | First work package is a lab spike of the envelope writer in the sandbox; fallback is a hand-written JSON writer for the subset we send.  |
| Sync handlers add latency to every save; Microsoft recommends < 2 s per plug-in.                                      | Budgets, analyzer limits, dashboards; prefer async and `Defer`; document that the processing variant is for fast reads and computations. |
| Rollback after a successful sync call leaves the handler's side effects in place.                                     | Sync handlers must be side-effect free or idempotent and compensable; write side effects go through the outbox.                          |
| Clock skew between Dataverse and the cluster.                                                                         | Relative timeout header is authoritative; absolute deadline is informational; HMAC window ±300 s.                                        |
| Online egress: public ingress needed; service tag ranges change.                                                      | WAF, HMAC/Entra on every request, automated allow-list updates.                                                                          |
| Personal data in broker, dead letter and idempotency store.                                                           | Encryption at rest, retention limits, least privilege, reference mode for sensitive tables.                                              |
| Re-triggering loops through write-backs.                                                                              | Re-entrancy marker, filtering attributes, `Depth` check in handlers.                                                                     |
| Operating a cluster, broker and store is new for project users.                                                       | One chart, defaults that work, kind-based local setup, runbooks.                                                                         |

## Open questions

1. **Broker:** is RabbitMQ acceptable as the default (on-premises friendly), with Azure Service Bus as an adapter for
   Azure-hosted clusters? Or should Service Bus be the default because production is online?
2. **Target platforms:** AKS only, on-premises Kubernetes (which distribution), or both? Is an internal DNS name with
   TLS available for on-premises CRM servers to reach the cluster?
3. **Async entry default:** is a static header key over HTTPS (built-in WebHook, no code) acceptable for the async
   variant, or must every request be HMAC-signed (then all async steps need our plug-in)?
4. **Callback identity:** should handlers write back as an application user only, or impersonate the initiating user
   where needed?
5. **Lab connectivity:** may the lab host firewall be opened for one port so the CRM VMs reach a kind cluster on the
   host, or should a dev cluster run inside the lab network?
6. **Budgets:** default synchronous budget 8 s and maximum 100 s as proposed? Microsoft recommends 2 s per plug-in.
7. **State store:** PostgreSQL for idempotency and outbox bookkeeping, or Redis, or Dataverse itself (slower, no new
   component)?
8. **Online authentication:** should online plug-ins use the Power Platform managed identity to send Entra tokens in
   addition to HMAC?
9. **Outbox table:** is a small managed solution with a project-owned table (publisher prefix) acceptable in customer
   environments?

## Phased implementation plan and effort

Estimates are person-days for one experienced developer, including tests to the project's definition of done.

| Phase | Work package                                                                                                                                                                                                                                                  | Acceptance criteria                                                                                                                                                                           | Effort |
| ----- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------ |
| 0     | Decisions on the open questions; ADR 0059 accepted or revised.                                                                                                                                                                                                | ADR status Accepted; open questions answered in the ADR.                                                                                                                                      | 0.5    |
| 1     | **Contract spike in the sandbox:** `RemoteExecutionContext` serialization, HMAC, `HttpClient` settings in a net462 plug-in on 9.1; golden payload files (redacted) from the lab.                                                                              | Plug-in builds the envelope in the sandbox; handler parses it; byte sizes recorded; golden files committed; spike code outside product code.                                                  | 2      |
| 2     | **Handler SDK core:** abstractions, platform JSON parsing, typed context, result and error mapping, deadline/cancellation, sync host, testing fakes.                                                                                                          | Unit tests ≥ 90 % coverage, mutation clean; contract tests against golden files (A1 and A2 bodies); `504` on deadline; i18n keys in all languages.                                            | 6      |
| 3     | **Plug-in runtime:** `HandlerPluginBase`, budget, envelope writer, signer, transport, outbox write, attributes, generator output, analyzers D365T016 to D365T023, manifest version 2, CLI registration of endpoints and secure configuration from references. | net462 and net11.0 build; tests with fake transport for every on-timeout behaviour; analyzer tests; manifest golden file; no new runtime assembly in the plug-in.                             | 8      |
| 4     | **Async pipeline:** gateway, `IHandlerQueue` with RabbitMQ adapter, worker host with retry and dead letter, idempotency store (PostgreSQL), reconciler, `dvt handler dlq`.                                                                                    | Integration tests with containers (nightly); duplicate delivery processed once; poison message dead-lettered after the configured attempts; reconciler replays a failed system job in a test. | 7      |
| 5     | **Packaging and infrastructure:** handler image, Helm chart, kind setup script, OpenTofu modules for AKS add-ons and identity, network policies.                                                                                                              | Chart lint and template tests in CI; `tofu validate` green; kind script brings up a sample handler; image passes the Containerfile lint.                                                      | 5      |
| 6     | **Lab live tests (9.1 on-premises):** reference handlers for both variants on a test table; budget, timeout, fallback, callback and reconciliation scenarios; measurements recorded.                                                                          | `npm run test:live` scenario suite passes; measured p95 within budget; all lab registrations cleaned up by the suite.                                                                         | 4      |
| 7     | **Online readiness** (when an online environment exists): public ingress, Entra/managed identity option, Service Bus adapter if chosen, live tests online.                                                                                                    | Same live suite green online; port 443 only; security review done.                                                                                                                            | 4      |
| 8     | **Documentation and template:** guide, `dvt new handler`, template project with one sample of each variant.                                                                                                                                                   | Template builds and tests in `pack:smoke`; guide reviewed.                                                                                                                                    | 3      |

Total: about **39.5 person-days** (roughly 8 weeks for one developer, 4 to 5 weeks with two in parallel after
phase 3; phases 2 and 3 can run in parallel after phase 1, phase 5 in parallel with phase 4).

## References

Microsoft Learn:

- [Analyze plug-in performance][perf]
- [Set timeout when making external calls in a plug-in][timeout]
- [Set KeepAlive to false when interacting with external hosts in a plug-in][keepalive]
- [Access external web services][webaccess]
- [Use webhooks to create external handlers for server events][webhooks]
- [Register a WebHook][registerwebhook]
- [Write a custom Azure-aware plug-in][azureaware]
- [IServiceEndpointNotificationService][notifyapi]
- [RemoteExecutionContext class][rec]
- [Azure integration][azureintegration]
- [Asynchronous service][asyncservice]
- [Custom APIs][customapi] (alternative synchronous entry: a custom API whose main operation is a handler plug-in, so
  callers outside the record pipeline use the same contract)
- [Set up Power Platform managed identity for Dataverse plug-ins][managedidentity]
- [Azure Service Bus quotas and limits][sbquotas]
- [Azure Functions on Kubernetes with KEDA][funckeda]
- [Asynchronous Request-Reply pattern][asyncreply]

Other:

- KEDA: <https://keda.sh/docs/> (scalers for RabbitMQ and Azure Service Bus; HTTP add-on)
- Knative Serving: <https://knative.dev/docs/serving/>
- Dapr: <https://docs.dapr.io/>
- kind: <https://kind.sigs.k8s.io/>

[perf]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/analyze-performance
[timeout]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/best-practices/business-logic/set-timeout-for-external-calls-from-plug-ins
[keepalive]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/best-practices/business-logic/set-keepalive-false-interacting-external-hosts-plugin
[webaccess]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/access-web-services
[webhooks]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/use-webhooks
[registerwebhook]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/register-web-hook
[azureaware]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/write-custom-azure-aware-plugin
[notifyapi]: https://learn.microsoft.com/en-us/dotnet/api/microsoft.xrm.sdk.iserviceendpointnotificationservice
[rec]: https://learn.microsoft.com/en-us/dotnet/api/microsoft.xrm.sdk.remoteexecutioncontext
[azureintegration]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/azure-integration
[asyncservice]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/asynchronous-service
[customapi]: https://learn.microsoft.com/en-us/power-apps/developer/data-platform/custom-api
[managedidentity]: https://learn.microsoft.com/en-us/power-platform/admin/set-up-managed-identity
[sbquotas]: https://learn.microsoft.com/en-us/azure/service-bus-messaging/service-bus-quotas
[funckeda]: https://learn.microsoft.com/en-us/azure/azure-functions/functions-kubernetes-keda
[asyncreply]: https://learn.microsoft.com/en-us/azure/architecture/patterns/async-request-reply

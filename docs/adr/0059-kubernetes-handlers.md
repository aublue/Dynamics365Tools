# 59. Kubernetes handlers triggered from Dataverse

- Status: Proposed
- Date: 2026-12-13

## Context

Some business logic should run in a Kubernetes cluster, like Azure Functions, but be started from the Dataverse event
pipeline: asynchronously (hand over the context, wait only for acceptance) or synchronously (get values or errors
back into the plug-in). Plug-ins are limited to two minutes, sandboxed plug-ins may only call DNS names, and the
built-in WebHook endpoint has a fixed 60 s timeout, ignores response bodies and retries only once on `502` to `504`.
A spike on 9.1 on-premises confirmed these limits there as well (details and evidence in
[the concept](../concepts/kubernetes-handlers.md#lab-spike-results)). The full design is in
[docs/concepts/kubernetes-handlers.md](../concepts/kubernetes-handlers.md).

## Decision (proposed)

- **One wire format:** the platform's `RemoteExecutionContext` JSON is the request body on every path; project
  metadata (spec version, handler, idempotency key, deadline, signature, `traceparent`) travels in `x-d365t-*`
  headers. Responses of the processing variant are a small versioned JSON with entity values in platform format and
  error keys, never texts.
- **Async variant:** default is the built-in WebHook step (no plug-in code, static header key over HTTPS) to a
  highly available gateway that verifies, deduplicates, enqueues and answers `202`; an own asynchronous plug-in is
  used when signing, trimming, reference payloads or run-time routing are needed. A reconciler replays failed system
  jobs from current record state, because the platform does not retry.
- **Processing variant:** always an own synchronous plug-in (`HandlerPluginBase`, source package, net462, no extra
  assemblies) with `HttpClient`, `ConnectionClose`, no `Expect: 100-continue`, HMAC-SHA256 signature with timestamp.
- **Time budget:** the HTTP timeout is the step budget or the remaining time (120 s minus a 10 s platform margin minus
  elapsed since plug-in start), whichever is smaller, minus a reserve; the relative remaining time is sent as a header
  and enforced by the handler SDK through cancellation. Per-step on-timeout behaviour: `Fail` (translated error),
  `FallBackToAsync`, `Defer` (both through a transactional outbox table and a later write-back) or `Ignore`. No
  retries except a connect failure with enough budget left.
- **Registration as code:** `[HandlerCall]` and `[HandlerWebhook]` attributes, endpoint keys resolved per
  environment, secrets only as references (secure configuration, WebHook auth value); manifest format version 2 with
  service endpoints; analyzer ids D365T016 to D365T024 reserved.
- **Cluster side:** ASP.NET Core handler SDK (gateway, worker, sync modes in one image), RabbitMQ behind an
  `IHandlerQueue` interface (Azure Service Bus adapter for Azure), KEDA for async workers, HPA with at least two warm
  replicas for sync handlers and the gateway, PostgreSQL idempotency store, one generic Helm chart installed by
  OpenTofu, kind with Podman for local clusters, OpenTelemetry with the trace id derived from `CorrelationId`.
- Not chosen: Dapr and Knative (extra control planes, scale-to-zero unwanted for sync), Azure Functions containers on
  KEDA (community support only), isolation mode none (not available online, not needed).

## Consequences

- Handlers share contract, early-bound types, i18n keys and testing fakes with plug-ins; A1 and A2 look the same to a
  handler.
- New operational components (gateway, broker, store) and a small managed solution for the outbox table.
- Synchronous handlers add latency to saves and must be side-effect free or compensable.

## Revisit when

- The open questions in the concept are answered (broker, target clusters, async authentication, callback identity,
  lab connectivity, budgets, state store, managed identity, outbox table).
- The sandbox spike shows that `DataContractJsonSerializer` cannot serialize the context in partial trust.
- Dataverse adds retries, response bodies or configurable timeouts to WebHooks.

## Product owner decisions (2026-12-13)

- Target platforms: AWS (EKS), Azure (AKS) and self-hosted Kubernetes are all supported. Queue, state store and secret
  access are abstractions with adapters (RabbitMQ for self-hosted, Azure Service Bus, AWS SQS; Azure Key Vault, AWS
  Secrets Manager, Kubernetes secrets) and OpenTofu modules per platform.
- The lab may open host firewall ports for the development cluster where needed.
- The remaining open questions are decided during implementation and recorded here before the status changes to Accepted.

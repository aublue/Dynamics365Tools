# 32. MSAL.NET only for authentication

- Status: Accepted
- Date: 2026-12-10

## Context

The connection component supports seven sign-in flows: client secret, certificate, federated credential (workload identity), managed identity, username and password, interactive browser and device code. Two libraries could cover them: MSAL.NET (`Microsoft.Identity.Client`) and `Azure.Identity`. Using both would mean two token caches, two logging and diagnostics paths and two sets of defaults.

## Decision

- All seven flows, including managed identity, use MSAL.NET. `Azure.Identity` is not used.
- User tokens are cached through `Microsoft.Identity.Client.Extensions.Msal` in the Linux keyring.
- The username and password flow uses the MSAL API that Microsoft marked obsolete. It is discouraged: it fails for accounts with multi-factor authentication, federation or conditional access. It logs a warning on every use and may be removed once MSAL drops the API or Microsoft retires the flow.
- Providers only map profile settings onto a narrow seam (`IIdentityClientFactory`), so the library can be replaced without touching the tools.

## Consequences

- One cache model, one diagnostics path and one redaction point for all flows.
- No dependency on the Azure SDK dependency tree.
- Features that exist only in `Azure.Identity` (for example its credential chain) are not available and have to be built on the provider list if needed.

## Revisit when

- MSAL.NET removes the username and password API or a required flow is missing in MSAL.NET.
- A hosted scenario needs a credential type that only `Azure.Identity` offers.

# 22. OpenTofu for infrastructure

- Status: Accepted
- Date: 2026-12-09

## Context

Infrastructure as code is needed for Azure and Power Platform resources.

## Decision

- OpenTofu is the tool; templates use only HCL that Terraform also understands.
- From the Azure phase on: Application Insights, Key Vault and managed identity, a Function App hosting the MCP HTTP endpoint, and Service Bus; storage only holds remote state.
- Functions target .NET 11 if supported, else .NET 10.

## Consequences

- Users can choose either tool; provider versions are pinned.

## Revisit when

- Terraform-only features are needed.
- The OpenTofu license or governance changes.

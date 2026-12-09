# 24. Project name, namespace and CLI name

- Status: Accepted
- Date: 2026-12-09

## Context

The working name contains a vendor product name; naming must avoid implying endorsement.

## Decision

- The repository keeps the descriptive name Dynamics365Tools; namespaces and package prefixes use D365Tools.*.
- The CLI command is dvt.
- Documentation states that the project is independent and not affiliated with the vendor.
- Before packages are published, the name is reviewed for trademark risk and may be changed.

## Consequences

- A rename is cheap now and costly after publication.

## Revisit when

- Before first package publication.
- The vendor objects or issues guidance.

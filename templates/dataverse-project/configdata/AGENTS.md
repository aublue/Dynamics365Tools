<!-- SPDX-License-Identifier: MIT -->

# Configuration data

Area rules for `configdata/`. The project rules in `../AGENTS.md` apply first; the section "Configuration data" of
`../README.md` has the background.

## Files

| File              | Written by                                   | Rule                                                        |
| ----------------- | -------------------------------------------- | ----------------------------------------------------------- |
| `data_schema.xml` | People (or the Configuration Migration tool) | Selects the tables, fields and filters that are transported |
| `data.xml`        | `dvt data export` only                       | Never edited by hand; sorted and deterministic              |
| `deletions.json`  | People                                       | Records to deactivate or delete in every environment        |

## Commands

```bash
dotnet tool run dvt -- data export --profile dev       # Dev -> data.xml
dotnet tool run dvt -- data diff --profile dev         # exit code 1 when Dev and the repository differ
dotnet tool run dvt -- data import --profile dev       # plan only
dotnet tool run dvt -- data import --profile dev --apply   # rebuild Dev from the repository, under the deployment lock
```

## Rules

- **Change records in Dev, then export** and review the diff of `data.xml` like code. A new configuration table goes
  into `data_schema.xml` first (and into `metadata/` if code uses it).
- **Removals** go into `deletions.json` (table, id, `deactivate` or `delete`, note); prefer `deactivate`. A record is
  never in the data and in the list at the same time: the export leaves listed records out. Keep the entry until every
  environment has imported it.
- **Only configuration and reference data:** no secrets, no personal data, no production data, no environment-specific
  values (URLs, user ids, mailbox addresses). Use environment variables for those.
- Test and Production receive the data only from the release pipeline with the federated credential (add the
  `dvt data import --apply` step described in `../README.md` to `release.yml`), never from a workstation.
- `dvt data import` against Dev keeps records that only Dev has and lists them; it never deletes anything that is not in
  `deletions.json`.
- Exchange with the Windows tooling only through `dotnet tool run dvt -- data convert --data configdata --out data.zip`
  (and back); transport always uses `dvt`.

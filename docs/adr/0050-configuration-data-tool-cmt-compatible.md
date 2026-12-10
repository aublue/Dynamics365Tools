# 50. Configuration data tool (CMT-compatible)

- Status: Accepted (live behaviour unverified)
- Refines: [ADR 26](0026-cmt-format-and-deletion-list.md)
- Date: 2026-12-10

## Context

[ADR 26](0026-cmt-format-and-deletion-list.md) keeps reference and configuration data in the format of the
Configuration Migration tool (CMT) and removes records through a versioned deletion list. The Microsoft tool runs only
on Windows; `pac data` is only partly usable on Linux. The project needs a Linux tool that reads and writes the same
files, so that data can be moved between our tooling, the Windows CMT and `pac data` in both directions, and that is
deterministic enough for reviews in the repository.

No Dataverse environment was available. Everything is tested against the in-memory organization service of
`D365Tools.Testing.Data` and against self-made reference files; behaviour against a live environment and against the
Windows tool is unverified.

### Evidence for the format

The format was reconstructed from public sources only; no Microsoft code was used:

- Microsoft Learn, "Create a schema to export configuration data"
  (https://learn.microsoft.com/power-platform/admin/create-schema-export-configuration-data): the schema lists tables
  and fields; "Configure Import Settings" selects fields that identify existing records in the target ("uniqueness"),
  and plug-ins can be disabled for the import; the export is a zip with the schema and the data.
- The CMT schema file Microsoft publishes for Power Pages configuration
  (`Custom_Portal_DV.xml`, linked from https://learn.microsoft.com/power-pages/admin/migrate-portal-configuration via
  https://go.microsoft.com/fwlink/?linkid=2186536). It shows the schema root `<entities>`, `<entity name displayname
etc primaryidfield primarynamefield disableplugins>`, `<fields>` with `<field displayname name type customfield
primaryKey updateCompare lookupType>` (several lookup targets separated by `|`), and `<relationships>` with
  `<relationship name manyToMany isreflexive relatedEntityName m2mTargetEntity m2mTargetEntityPrimaryKey>`. Field types
  seen there: `string`, `guid`, `number`, `bigint`, `float`, `bool`, `datetime`, `entityreference`, `optionsetvalue`,
  `state`, `status`. In that file `updateCompare="true"` appears on primary key fields.
- Third-party documentation of the data file (TALXIS tools, `docs/configuration-migration.md` on GitHub), consistent
  with the above: `data.xml` has `<entities><entity name displayname><records><record id><field name value
lookupentity lookupentityname/></record></records><m2mrelationships><m2mrelationship sourceid targetentityname
targetentitynameidfield m2mrelationshipname><targetids><targetid/></targetids></m2mrelationship></m2mrelationships>
</entity></entities>`; value forms: yes/no `True`/`False`, dates `2024-01-15T10:30:00.0000000Z`, decimals with a dot,
  choices as numbers, multi-select choices as `[-1,1,2,-1]`; `decimal` and `money` field types.

## Decision

### Files

- A data folder in the repository (default `configdata/`) holds `data_schema.xml` (CMT schema), `data.xml` (CMT data)
  and optionally `deletions.json`. The tool also reads and writes the CMT zip (`[Content_Types].xml`, `data.xml`,
  `data_schema.xml`) for exchange with the Windows tool and `pac data`; `dvt data convert` turns one into the other.
- The schema is written by people (or by the Windows tool) and is never rewritten by the tool. It is the single source
  for what is exported and imported. A `filter` element of an entity may hold FetchXML (a whole `fetch` or a
  `filter`); supported is one and-filter of conditions with `eq`, `ne`/`neq`, `null`, `not-null`, `in`, `like`,
  `gt`, `ge`, `lt`, `le` on fields of the table. Other filters are refused rather than guessed.
- `data.xml` is written deterministically: tables in schema order, records by id, fields by name (the primary id
  field included, as the CMT writes it), many-to-many associations by relationship and source id, ids in lower case,
  UTF-8 without byte order mark, LF line ends, line breaks in values as character references, no timestamp. Values
  use the forms above; decimals without trailing zeros; floats round-trip exactly. Empty fields are omitted.
- The zip is written with a fixed entry order and fixed entry times, so the same data gives the same bytes.

### Matching records

- Records are matched by their GUID first: the CMT keeps record ids, and so does this tool (new records are created
  with the id from the file).
- Fields with `updateCompare="true"` other than the primary key form the alternative key: a record whose id is not
  in the target is matched by the values of those fields (lookups by target table and id). A key value that occurs
  twice in the file or in the environment is an error, never a guess. `updateCompare` on the primary key alone means
  "match by id", as in the Microsoft sample.
- Lookups and associations to tables in the data follow the matches; lookups to tables outside the data keep their
  id. A lookup to a table in the data whose id is neither in the file nor in the environment is an error.

### Import

- The import plans first and writes nothing without `--apply`. Tables are ordered by their lookups; lookups that form
  a cycle (or point to the own table) are set in a second pass. Lookups that are part of the key must not form a
  cycle. Records that must be inactive are created active and deactivated in the second pass.
- Only changed fields are updated; a field the file omits is cleared. The associations of records in the file follow
  the file (missing ones are added, others removed). Records of the filtered scope that only exist in the environment
  are reported as extras and kept.
- Requests go in `ExecuteMultiple` batches (1 to 1000, default 200) that stop at the first fault. With a profile the
  import only runs against Dev and holds the deployment lock while writing; Test and production get data only from a
  pipeline (federated credential), as for solution deployments.
- `disableplugins` is read but not honoured: switching plug-ins off is a change to the environment that needs its own
  decision. The import runs with plug-ins enabled.

### Deletions

- Deletions come only from the versioned deletion list (`deletions.json`, format version 1, JSON schema in
  `schemas/configdata-deletions.schema.json`): table, id, action (`deactivate` or `delete`) and a note. The default
  action is `deactivate` when the schema lists a state field for the table, else `delete`; `deactivate` without a state
  field is refused. Deactivation sets the state to inactive only when the record is active; deletes run last, in
  reverse dependency order. A record must not be in the data and in the list; export leaves listed records out.
- The `--prune` option of the first draft (delete every record only in the environment) is dropped: it duplicated the
  deletion list, could not be reviewed in the repository and did not work in pipelines. Extras are reported instead.

## Consequences

- Data files stay exchangeable with the Windows CMT and `pac data`, and diffs in reviews show only real changes.
- Records keep their ids across environments, as with the CMT; records created by hand in several environments are
  matched through `updateCompare` fields.
- Fields the schema does not list are never touched. Files with fields, tables or values the schema does not allow are
  refused with the table, field and record named.

## Open points

- Unverified against the Windows tool and `pac data`: the content of `[Content_Types].xml`, whether files without the
  `timestamp` attribute of `data.xml` are accepted, and the exact value forms of the less common types.
- `lookupentityname` is written only when the environment returns the name of the target; lookups to records outside
  the data are not resolved by name when the id differs.
- The intersect table columns of many-to-many relationships are assumed to be named like the primary id fields.
- The deletion list identifies records by id only.
- `disableplugins` is not honoured.

## Revisit when

- A live environment or the Windows tool shows a difference in the format.
- Plug-ins must be switched off for imports.

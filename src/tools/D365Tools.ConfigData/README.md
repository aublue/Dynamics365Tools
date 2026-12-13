# D365Tools.ConfigData

Configuration and reference data in the format of the Configuration Migration tool (CMT), used by
`dvt data export|import|diff|convert`. A Linux replacement for the Windows tool that reads and writes the same files.
License: AGPL-3.0-only. Target framework: `net11.0`. Decisions: ADR 0026 and ADR 0050.

> **Live verification.** `dvt data export` and `dvt data diff` were verified by hand against Dynamics 365 CE 9.1
> on-premises (Windows authentication). **Not** verified live yet: `dvt data import --apply`, Dataverse online and
> files of the Windows tool. Everything is also tested against the in-memory organization service of
> `D365Tools.Testing.Data` and self-made reference files.

## Files

A data folder (default `configdata/`) or a CMT zip:

| File              | Content                                                                                        |
| ----------------- | ---------------------------------------------------------------------------------------------- |
| `data_schema.xml` | CMT schema: tables, fields with types, `updateCompare` fields, many-to-many relationships.     |
| `data.xml`        | CMT data, written by `dvt data export` (or the Windows tool) in a deterministic form.          |
| `deletions.json`  | Optional versioned deletion list (`schemas/configdata-deletions.schema.json`); not in the zip. |

A schema table:

```xml
<entity name="acme_setting" displayname="Setting" primaryidfield="acme_settingid" primarynamefield="acme_name">
  <fields>
    <field displayname="Setting" name="acme_settingid" type="guid" primaryKey="true" />
    <field updateCompare="true" displayname="Name" name="acme_name" type="string" />
    <field displayname="Category" name="acme_categoryid" type="entityreference" lookupType="acme_category" />
    <field displayname="Status" name="statecode" type="state" />
  </fields>
  <relationships>
    <relationship name="acme_setting_region" manyToMany="true" isreflexive="false" relatedEntityName="acme_setting_region"
      m2mTargetEntity="acme_region" m2mTargetEntityPrimaryKey="acme_regionid" />
  </relationships>
  <filter>&lt;filter&gt;&lt;condition attribute="statecode" operator="eq" value="0" /&gt;&lt;/filter&gt;</filter>
</entity>
```

Field types: `string`, `guid`, `number`, `bigint`, `decimal`, `float`, `money`, `bool`, `datetime`, `optionsetvalue`,
`optionsetvaluecollection`, `state`, `status`, `entityreference`. The optional `filter` holds FetchXML: one and-filter
of conditions (`eq ne neq null not-null in like gt ge lt le`) on fields of the table.

The matching `data.xml`:

```xml
<entities xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <entity name="acme_setting" displayname="Setting">
    <records>
      <record id="20000000-0000-0000-0000-000000000001">
        <field name="acme_categoryid" value="10000000-0000-0000-0000-000000000001" lookupentity="acme_category" lookupentityname="Root" />
        <field name="acme_name" value="Feature.A" />
        <field name="acme_settingid" value="20000000-0000-0000-0000-000000000001" />
        <field name="statecode" value="0" />
      </record>
    </records>
    <m2mrelationships>
      <m2mrelationship sourceid="20000000-0000-0000-0000-000000000001" targetentityname="acme_region" targetentitynameidfield="acme_regionid" m2mrelationshipname="acme_setting_region">
        <targetids>
          <targetid>30000000-0000-0000-0000-000000000001</targetid>
        </targetids>
      </m2mrelationship>
    </m2mrelationships>
  </entity>
</entities>
```

A deletion list:

```json
{
  "formatVersion": 1,
  "deletions": [
    {
      "table": "acme_setting",
      "id": "c4d5e6f7-a8b9-4c0d-9e1f-2a3b4c5d6e7f",
      "action": "deactivate",
      "note": "Replaced."
    }
  ]
}
```

## Behaviour

- Records match by id, then by the values of their `updateCompare` fields (the primary key excluded); lookups and
  associations to tables in the data follow the matches.
- Import plans first; `--apply` writes in `ExecuteMultiple` batches. Lookup cycles and self references are set in a
  second pass, inactive records are deactivated there. Fields a record omits are cleared; associations of records in
  the file follow the file. Records only in the environment are reported as extras and kept.
- Deletions come only from the deletion list: deactivate (default when the table has a state field) or delete.

## Code

- `IConfigDataService` / `ConfigDataService`: export, import (plan and batches), diff and convert. The caller checks
  the environment first with `DataGuard` or connects in pipeline mode.
- `Schema`: `SchemaLoader` (CMT schema), `FetchFilter` (FetchXML filters), `TableOrder` (import order, deferred
  lookups).
- `Values`: `ValueCodec` (SDK values and their CMT text).
- `Files`: `DataXml` (deterministic writer, checking reader), `DataPackage` (folder and zip), `DeletionList`.
- `Environment`: paged reads of the schema fields and intersect tables, indexed by id and `updateCompare` values.
- `Import`: `ImportPlanner` (matches, passes, associations, deletions) and `BatchExecutor` (`ExecuteMultiple`).

Errors are `D365Exception`s with `configdata.*` keys; the English texts are in `i18n/en.json`.

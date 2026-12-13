---
name: add-column
description: Add a Dataverse column or table to the project (Dev, metadata snapshot, early-bound regeneration, export). Use when a task needs a new or changed column or table.
---

Follow the playbook "Add a column or a table" in `AGENTS.md`; this skill only orders the steps.

1. Read `AGENTS.md` (golden rules, definition of done) and `solutions/AGENTS.md`.
2. Check with the MCP tools `describe_table` and `search_metadata` what already exists in Dev.
3. Ask the user to create or approve the schema change in their developer solution in Dev.
4. Update `metadata/` and `d365tools.config.json`, then run `npm run gen` and use only the generated constants.
5. Export the developer solution as described in `solutions/AGENTS.md`, then run the definition of done.

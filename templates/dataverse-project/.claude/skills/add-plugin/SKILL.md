---
name: add-plugin
description: Add a Dataverse plug-in step or custom API with registration attributes, tests and an updated registration manifest. Use when a task needs server-side logic.
---

Follow the playbook "Add a plug-in step or a custom API" in `AGENTS.md`; this skill only orders the steps.

1. Read `AGENTS.md` and `backend/AGENTS.md`.
2. Scaffold with `dvt new plugin` or `dvt new custom-api` (try `--dry-run` first); never start from a blank file.
3. Implement against the generated early-bound types, keep the class `partial`, put rules in static classes.
4. Write the tests first for every branch and error key, in every language.
5. Rebuild for `net462`, rewrite `backend/Plugins/registration.json` with `dvt plugin manifest`, then run the
   definition of done.

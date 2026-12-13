---
name: change-config-data
description: Change configuration or reference data (Configuration Migration format) through Dev and the export, including deletions. Use when settings or reference records must change in every environment.
---

Follow `configdata/AGENTS.md`; this skill only orders the steps.

1. Read `AGENTS.md` (golden rules 7 and 8) and `configdata/AGENTS.md`.
2. Check the current state with `dvt data diff`.
3. Change the records in Dev (with the user's approval), or add removals to `configdata/deletions.json`.
4. Export with `dvt data export`; never edit `configdata/data.xml` by hand.
5. Review the diff for secrets, personal data and environment-specific values, then commit.

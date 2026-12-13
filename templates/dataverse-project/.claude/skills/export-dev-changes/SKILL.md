---
name: export-dev-changes
description: Bring changes made in the Dev environment (maker portal or MCP customizing tools) into the repository and prove that Dev and the repository match. Use after every change in Dev.
---

Follow "Dev loop" in `solutions/AGENTS.md`; this skill only orders the steps.

1. Read `AGENTS.md` (golden rules 1 to 3) and `solutions/AGENTS.md`.
2. Build first: `npm run build` and the `net462` plug-in build from the definition of done in `AGENTS.md`.
3. Export the developer solution with `dvt solution export` and review the unpacked diff with the user.
4. Run `dvt env diff`; it must report no difference.
5. Run the definition of done and commit code and solution source together.

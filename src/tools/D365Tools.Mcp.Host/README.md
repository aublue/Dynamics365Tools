<!-- SPDX-License-Identifier: AGPL-3.0-only -->

# D365Tools.Mcp.Host (`d365tools-mcp`)

The MCP server for Dataverse over stdio, packed as a .NET tool with the command `d365tools-mcp`. License:
AGPL-3.0-only. Target framework: `net11.0`.

```bash
dotnet tool install --global D365Tools.Mcp.Host
d365tools-mcp --profile dev
```

All logic lives in `D365Tools.Mcp`; see its README for the tools, the safeguards and the client configuration.

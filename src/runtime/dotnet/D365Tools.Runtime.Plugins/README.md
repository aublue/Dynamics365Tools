<!-- SPDX-License-Identifier: MIT -->

# D365Tools.Runtime.Plugins

Plug-in base for Dataverse: `PluginBase` with a per-execution composition root, fluent execution-context checks
(message, stage, mode, table, images, depth, re-entry, changed columns), typed accessors, keyed and translated errors,
and the registration attributes (`PluginStep`, `PluginImage`, `CustomApi*`) that `dvt plugin manifest` reads.
License: MIT.

This is a **source package**. It ships C# sources and an MSBuild file instead of an assembly, so the runtime is
compiled into the plug-in assembly:

- `net462` (the assembly Dataverse loads): the plug-in runtime plus the error and translation runtime
  (`D365Tools.Runtime.Errors`, `D365Tools.Runtime.I18n`) and the compiler attribute polyfills. The signed plug-in
  assembly depends on nothing but the plug-in SDK.
- `net11.0` (the unit-test flavour): the plug-in runtime; errors and translations come from the
  `D365Tools.Runtime.Errors` package.

```xml
<ItemGroup Condition="'$(TargetFramework)' == 'net462'">
  <PackageReference Include="Microsoft.CrmSdk.CoreAssemblies" />
</ItemGroup>
<ItemGroup Condition="'$(TargetFramework)' != 'net462'">
  <PackageReference Include="Microsoft.PowerPlatform.Dataverse.Client" />
</ItemGroup>
<ItemGroup>
  <PackageReference Include="D365Tools.Runtime.Plugins" />
  <PackageReference Include="D365Tools.Analyzers" PrivateAssets="all" />
</ItemGroup>
```

The sources need `Nullable` enabled and `LangVersion` `latest`. Set `D365ToolsRuntimePolyfills` to `false` if the
project defines the nullable and `init` polyfills itself. `dotnet new dataverse-project` (package
`D365Tools.Templates`) creates a project that is set up this way.

# ADR draft: Multi-targeting plug-in code (net462 + net11.0) with shared projects

Status: draft (spike S4), 2026-12-09. Environment: Fedora, .NET SDK 11.0.100, OpenSSL 4.0.3, no Windows.
Everything below was built and run in `spikes/s4-multitarget/` (self-contained: own `global.json`,
`Directory.Build.props`, `Directory.Packages.props`).

## Decision summary

1. Early-bound code lives in a shared project `EarlyBound.projitems` (no `.shproj` needed). It is imported with a
   plain `<Import Project="../EarlyBound/EarlyBound.projitems" Label="Shared" />`. Works with `dotnet build` on Linux.
2. The plug-in project multi-targets `net462;net11.0`:
   - `net462` references `Microsoft.CrmSdk.CoreAssemblies` (`PrivateAssets="all"`).
   - `net11.0` references `Microsoft.PowerPlatform.Dataverse.Client` (it ships its own `Microsoft.Xrm.Sdk` /
     `Microsoft.Crm.Sdk.Proxy` for net8.0/net10.0).
3. Unit tests are a plain `net11.0` MSTest project with a `ProjectReference` to the multi-targeted plug-in project;
   MSBuild picks the `net11.0` build. No linking needed.
4. Modern C# works on net462 with a small polyfill file; a short list of features must be banned (below).
5. `dotnet pack` produces a plug-in NuGet package on Linux.

## Answers

### Q1 Shared project
`src/EarlyBound/EarlyBound.projitems` (+ `Account.cs`: `Account : Entity`, typed properties, nested `Fields`
constants, `[EntityLogicalName]`). A `.projitems` needs only `HasSharedItems`, `SharedGUID`, `Import_RootNamespace`
and `Compile Include="$(MSBuildThisFileDirectory)..."`. It is imported by Plugin (both TFMs) and Client.
Note: `EntityLogicalNameAttribute` is in `Microsoft.Xrm.Sdk.Client`. Compiles unchanged against both Xrm SDK flavours.

### Q2 net462 plug-in, strong-named, on Linux
Builds, output `S4.Plugin.dll` with `PublicKeyToken=0b06085b56b07296` (checked via `AssemblyName.GetAssemblyName`).
- `Microsoft.NETFramework.ReferenceAssemblies` is added implicitly by the SDK for net4x on non-Windows (version
  1.0.3). Do not add it explicitly (duplicate-reference error NU1504). With Central Package Management the SDK-added
  reference still resolves; keeping a `PackageVersion` entry for it is harmless.
- Key generation without `sn.exe`: `tools/KeyGen` (C#, `RSA.ExportParameters` -> PRIVATEKEYBLOB). Run:
  `dotnet run --project tools/KeyGen -- throwaway.snk`. Roslyn accepts it via `AssemblyOriginatorKeyFile`.
  `*.snk` is git-ignored.
- **Linux finding (important):** Roslyn signs strong names with SHA-1 (`RSA.SignHash(SHA1)`). On Fedora (crypto
  policy DEFAULT, `rh-allow-sha1-signatures = no`, OpenSSL 4) the compiler crashes with
  `OpenSslCryptographicException: error:03000098 invalid digest`. `OPENSSL_ENABLE_SHA1_FOR_SIGNATURES=1` does NOT
  help on OpenSSL 4. `[assembly: AssemblyAlgorithmId(SHA256)]` does NOT help. Working workaround: a tiny OpenSSL
  config (`openssl-allow-sha1.cnf`, sets `rh-allow-sha1-signatures = yes`) and
  `export OPENSSL_CONF=$PWD/openssl-allow-sha1.cnf` before `dotnet build`. Ubuntu CI runners are not affected
  (not verified here). The dev container image must ship this config. Also use `-p:UseSharedCompilation=false`
  or `dotnet build-server shutdown` when the env var changes, as the compiler server keeps the old environment.
- The real production key must never be generated in the repo; only a public-key / delay-sign or CI secret flow.

### Q3 net11.0 client library
`src/Client` (`net11.0`, `Microsoft.PowerPlatform.Dataverse.Client` 1.2.27, imports the same `.projitems`,
uses `ServiceClient` as `IOrganizationService`). Builds with 0 warnings.

### Q4 Test strategy
Tested and passing (4 MSTest tests, `dotnet test tests/Plugin.Tests`, net11.0, NSubstitute for
`IPluginExecutionContext`).
- Best: multi-target plug-in `net462;net11.0`, with net11.0 on **Dataverse.Client**. Reason: native net8/10 build
  of Xrm.Sdk, no NU1701 compat warning, and the tests run against what real tools (MCP, CLI) use.
- `Microsoft.CrmSdk.CoreAssemblies` on net11.0: restores via fallback to net4x (warning **NU1701**; fails with
  warnings-as-errors) and in this spike the 4 tests also passed (it copies the net462 `Microsoft.Xrm.Sdk.dll`
  741,920 bytes, version 9.0.0.0). It is unsupported territory (WCF/`System.ServiceModel` code paths such as
  `OrganizationServiceProxy` are likely to break at runtime). Do not use it for net11.0. Switch for the experiment:
  `-p:Net11Sdk=CoreAssemblies`.
- Both packages together: compile succeeds (identical assembly identity `Microsoft.Xrm.Sdk, 9.0.0.0`, so no
  CS0433), but at runtime one file silently wins. In `tools/ConflictProbe` the net462 CoreAssemblies copy (741,920
  bytes) won over the Dataverse.Client one (732,600 bytes). Rule: never reference both in one project/graph.
  Architectural test: reject any net11.0 project that references `Microsoft.CrmSdk.CoreAssemblies`.
- Linking (`<Compile Include ... Link=...>`) is not needed; a `ProjectReference` to the multi-targeted project is
  enough. The multi-targeted plug-in project is only built for net11.0 when referenced by the tests.
- Not verified: Dataverse.Client for `net462` as the plug-in reference (not recommended: pulls many dependencies
  that the sandbox cannot load, and plug-ins must compile against the platform's own Xrm.Sdk).

### Q5 C# features on net462
Baseline: `LangVersion=latest`, `Nullable=enable`. All verified by compile with the SDK 11 compiler.

Works with no or tiny polyfills (`src/Plugin/Polyfills.cs`, guarded by `#if NETFRAMEWORK`):
- file-scoped namespaces, pattern matching (switch expressions, property/positional/relational/`and`/`or`/`not`
  patterns), `is not null`, using declarations, static local functions, tuples/deconstruction, nullable reference
  types, local functions, `nameof`, interpolated strings.
- records and `init`: needs `IsExternalInit`. `required`: needs `RequiredMemberAttribute`,
  `CompilerFeatureRequiredAttribute`, (`SetsRequiredMembersAttribute` for ctors). Record structs work too.
- Nullable attributes: `AllowNull`, `DisallowNull`, `MaybeNull`, `NotNull`, `NotNullWhen`, `MaybeNullWhen`
  (polyfilled; add `NotNullIfNotNull`, `MemberNotNull` when needed).
- `CallerArgumentExpression` needs the attribute polyfill.

Ban (compile error or runtime-dependent):
- Default interface methods (CS8701), static abstract/virtual interface members and generic math (CS8919),
  covariant return types (CS8830). Compiler flags these on net462 automatically.
- `System.Index`/`Range` (`a[1..]`, `^1`): CS0518 (needs polyfill types plus `RuntimeHelpers.GetSubArray`; ban).
- `ArgumentNullException.ThrowIfNull` and sibling `ThrowIf*` helpers (CS0117). The analyzers CA1510-CA1513 suggest
  them, so they are disabled in `Directory.Build.props`. Write an own `Guard` helper.
- `[ModuleInitializer]`: CA2255 and bad idea in plug-ins.
- `HashCode` (CS0103), `string.Contains(char)` and friends: silently binds to LINQ `Enumerable.Contains<char>` on
  net462 (works, but different performance/semantics); `ToHashSet` (CS1061), `Append/Prepend` variants etc.
  Rule: any API absent from net462 breaks the build, so run the `net462` compile in CI.
- Span/`stackalloc`, `System.Memory`, async streams (`IAsyncEnumerable`), `System.Text.Json`, `ValueTuple`
  compile on net462 only because the CoreAssemblies dependency graph brings `System.Memory`,
  `Microsoft.Bcl.AsyncInterfaces`, `System.ValueTuple` etc. into the build output. A plain (non-package) plug-in
  assembly cannot load them in the sandbox. Ban Span-heavy APIs, async streams, and extra libraries in the
  plug-in assembly (or use a plug-in package, see Q6). `ValueTuple` is the borderline case: allowed only if the
  package route is used.
- Also ban: `async`/threading beyond what the sandbox allows, reflection-heavy code, `default` interface
  implementations, unmanaged function pointers, `Unsafe`.
- Runtime/behaviour differences (net462 vs net11.0), covered by integration tests only: culture/`string.Normalize`
  ICU vs NLS, `DateTime`/time zones, `Dictionary` order, JSON serializer, `HttpClient` stack, GC/threading.

### Q6 Plug-in package vs single assembly
- `dotnet pack` works on Linux. `dotnet pack src/Plugin -p:TargetFrameworks=net462 -o <dir>` (restrict to net462,
  otherwise the package would also get `lib/net11.0`) gave `S4.Plugin.0.0.1.nupkg` containing
  `lib/net462/S4.Plugin.dll` (signed) and a nuspec with an empty `.NETFramework4.6.2` dependency group, because
  CoreAssemblies has `PrivateAssets="all"` (the platform provides these assemblies; they must not be packaged).
- Shape of Microsoft's own plug-in packaging (read from `Microsoft.PowerApps.MSBuild.Plugin` 2.16.1, which
  `pac plugin init` references; unpacked and read only, not executed): the nupkg is built with `dotnet pack`;
  `GeneratePackageOnBuild=true`; `IncludeBuildOutput=false`; the **published folder** (`$(PublishDir)\*.*`) is put in
  `lib/<tfm>/` through `TargetsForTfmSpecificBuildOutput`, so dependent assemblies travel with the plug-in. Its
  tasks have a net6.0 flavour (so it can run on Linux) but add telemetry calls (`PpbtTelemetry*`); we do not need it
  and can reproduce the shape with a 10-line target.
- Plug-in package vs assembly: packages allow dependencies (no ILMerge), and the package is then registered as a
  package, not an assembly. Constraint to carry into the plan: package target must be net462, and the package
  upload and registration need a real environment (not verifiable here). Recommended default: single signed
  assembly for plug-ins without extra dependencies; plug-in package when a dependency is required. Open: whether
  the runtime library (which is compiled in via `.projitems`) ever needs outside dependencies.

## Recommended settings

`Directory.Build.props` (see file in this spike):
```xml
<LangVersion>latest</LangVersion><Nullable>enable</Nullable><ImplicitUsings>disable</ImplicitUsings>
<TreatWarningsAsErrors>true</TreatWarningsAsErrors><AnalysisLevel>latest-recommended</AnalysisLevel>
<EnableNETAnalyzers>true</EnableNETAnalyzers><Deterministic>true</Deterministic>
<NoWarn>$(NoWarn);CA1510;CA1511;CA1512;CA1513</NoWarn>   <!-- Throw helpers do not exist on net462 -->
```
`Directory.Packages.props`: Central Package Management + `CentralPackageTransitivePinningEnabled`; pin
`System.Security.Cryptography.Pkcs` and `.Xml` to 10.0.16 to clear the NU1902/NU1903 advisories that the Dataverse
SDK packages bring in transitively (with the pins: 0 warnings on both TFMs and the client).
Plug-in csproj: `<TargetFrameworks>net462;net11.0</TargetFrameworks>`, `SignAssembly=true`,
`AssemblyOriginatorKeyFile`, conditional package references as in `src/Plugin/Plugin.csproj`. Tests: CA1707
(underscores in test names) suppressed.
Note: when the repo is used inside a parent folder that has its own `Directory.Packages.props` (e.g. a nested
worktree), a local `Directory.Packages.props` is needed so MSBuild stops searching upward.

## Exact versions
- .NET SDK 11.0.100 (`global.json`, rollForward latestFeature)
- Microsoft.CrmSdk.CoreAssemblies 9.0.2.60
- Microsoft.PowerPlatform.Dataverse.Client 1.2.27
- Microsoft.NETFramework.ReferenceAssemblies 1.0.3 (SDK-implicit)
- MSTest 4.5.3, Microsoft.NET.Test.Sdk 18.13.0, NSubstitute 6.2.0
- System.Security.Cryptography.Pkcs / .Xml 10.0.16 (pins)
- Inspected only: Microsoft.PowerApps.MSBuild.Plugin 2.16.1

## Commands run and outcomes
- `dotnet run --project tools/KeyGen -- throwaway.snk` -> 1172-byte key file. OK.
- `dotnet build src/Plugin` (default env) -> FAIL on net462: OpenSSL `invalid digest` (SHA-1 signing).
- Same with `OPENSSL_ENABLE_SHA1_FOR_SIGNATURES=1` or SHA256 `AssemblyAlgorithmId` -> FAIL (unchanged).
- Same with `OPENSSL_CONF=openssl-allow-sha1.cnf` -> OK, both TFMs, 0 warnings, 0 errors.
- `dotnet build src/Client` -> OK. `dotnet test tests/Plugin.Tests` -> Passed 4/4 (Dataverse.Client flavour).
- `dotnet test tests/Plugin.Tests -p:Net11Sdk=CoreAssemblies` -> Passed 4/4 with NU1701 (warning-as-error unless
  suppressed).
- `dotnet build tools/ConflictProbe` (both packages) -> compiles; `dotnet run` shows CoreAssemblies copy wins.
- Feature probes via `-p:DefineConstants=PROBE_*` on `src/Plugin/FeatureProbe.cs`: RANGE CS0518, DIM CS8701,
  STATICABSTRACT CS8919, THROWIFNULL CS0117, COVARIANT CS8830, MODINIT CA2255, HASHCODE CS0103; SPAN,
  ASYNCSTREAM, DEFAULTLITERAL compile (see caveat in Q5).
- `dotnet pack src/Plugin -p:TargetFrameworks=net462` -> nupkg with `lib/net462/S4.Plugin.dll`, public key token
  present. OK.
- Without a local `Directory.Packages.props` the parent's CPM was picked up: NU1008 (versions on references).

## Open risks
- SHA-1 strong-name signing under strict crypto policies; needs the OpenSSL config in dev container and CI image
  (Roslyn limitation; real fix would be SHA-256 strong naming, which Roslyn does not offer here).
- Strong-name validity of the signed output was not verified on .NET Framework (no Windows, no `sn -v`).
- Plug-in package upload, registration and sandbox behaviour are not verifiable here; shape derived from reading
  Microsoft's build targets and docs knowledge only.
- CoreAssemblies on net11.0 tests passed only for trivial code; do not rely on it.
- Transitive pins of Pkcs/Xml to 10.x on net462 are untested at runtime; the plug-in does not use them directly.
- Dataverse.Client `Microsoft.Xrm.Sdk` (net8/10 build) can drift in behaviour from the net462 sandbox build;
  integration tests against a real environment remain necessary.
- Package versions move quickly (Dataverse.Client, MSTest, pins); automated updates should cover them.

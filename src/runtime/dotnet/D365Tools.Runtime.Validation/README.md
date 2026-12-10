# D365Tools.Runtime.Validation

Runs the TypeScript validation rules (`@d365tools/validation`) in plug-ins through
[Jint](https://github.com/sebastienros/jint). Targets `net462` (plug-in sandbox) and `net11.0`.

License: MIT. Design: ADR 0042. Jint and its dependencies ship as dependent assemblies of the
plug-in package; never ILMerge them.

## Use

```csharp
public sealed class AccountValidationPlugin : PluginBase
{
    // Parsed once per process; immutable and thread-safe.
    private static readonly ValidationScript Rules =
        ValidationScript.FromEmbeddedResource(typeof(AccountValidationPlugin).Assembly);

    protected override void ConfigureServices(PluginServices services)
    {
        services.Add(_ => ValidationTextCatalog.Including(ProjectTexts.Catalog));
        services.Add(_ => new RecordValidator(Rules));
    }

    protected override void Execute(PluginExecution execution)
    {
        var context = execution.Context;
        context.Expect()
            .Message(PluginMessage.Create, PluginMessage.Update)
            .Stage(PluginStage.PreValidation, PluginStage.PreOperation)
            .Mode(PluginMode.Synchronous)
            .Entity<Account>()
            .HasTarget()
            .Validate();
        var account = context.TryGetPreImage<Account>(out _)
            ? context.GetMerged<Account>()
            : context.GetTarget<Account>();
        execution.Get<RecordValidator>().ThrowIfInvalid(account);
    }
}
```

The test project contains the complete sample (`AccountValidationPluginTests`).

- `ValidationScript.FromEmbeddedResource` reads `validation-rules.js` (or another resource name);
  `FromSource` takes the text, for example from the step configuration.
- `RecordValidator` creates a new engine per validation with `ValidationLimits` (default 2 s,
  1,000,000 statements, recursion 64, 32 MB, 250 ms per regular expression).
- `Validate` returns all failures; `ThrowIfInvalid` throws the first as a `D365Exception` with the
  rule's key, values and `field`.
- `validation.unknownTable` means the bundle has no rules for the table; `validation.scriptFailed`
  (with `reason`) covers broken bundles, script errors, exceeded limits and contract violations.
- For updates, register a pre-image with every column the rules read.

## Measurements

Account rules, Debug, net11.0: first validation in a process about 0.6 s (Jint JIT warm-up), then
about 0.5 ms per validation. The sandbox smoke test is still open (ADR 0042).

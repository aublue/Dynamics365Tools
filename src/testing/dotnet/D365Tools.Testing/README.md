# D365Tools.Testing

Test doubles for Dataverse plug-ins, MIT licensed. They let a plug-in run in a unit test without a Dataverse
environment: build an execution context, hand the plug-in a service provider, and inspect what it did.

## Target frameworks

The package multi-targets `net462` and `net11.0`, so test projects on either side work.

- `net462` references `Microsoft.CrmSdk.CoreAssemblies`, the SDK that plug-ins compile against.
- `net11.0` references `Microsoft.PowerPlatform.Dataverse.Client`, whose `Microsoft.Xrm.Sdk` has the same assembly
  identity.

Evidence: every type used here (`IPluginExecutionContext` to `IPluginExecutionContext7`, `ITracingService`,
`IOrganizationServiceFactory`, `IServiceEndpointNotificationService`, `Microsoft.Xrm.Sdk.PluginTelemetry.ILogger`)
compiles with no change on both flavours. The two SDKs are never referenced together for one target framework. The
tests run on `net11.0`; the `net462` build is checked by building the solution.

## Build a context

```csharp
var target = new Account { Id = Guid.NewGuid(), Name = "Contoso" };

var context = new PluginContextBuilder()
    .Message("Update")
    .Stage(PluginStage.PreOperation)
    .Mode(ExecutionMode.Synchronous)
    .Target(target)                       // also sets PrimaryEntityName and PrimaryEntityId
    .PreImage("PreImage", new Account { Name = "Before" })
    .PostImage("PostImage", target)
    .InputParameter("ConcurrencyBehavior", 1)
    .SharedVariable("Flag", true)
    .UserId(userId)
    .InitiatingUserId(initiatorId)
    .BusinessUnitId(unitId)
    .OrganizationId(orgId)
    .CorrelationId(correlationId)
    .IsInTransaction()
    .Build();
```

Other options: `Entity<Account>()` (table name from the early-bound type), `Target(EntityReference)` for delete,
`PrimaryEntityName`, `SecondaryEntityName`, `OutputParameter`, `Depth`, `OrganizationName`, `OperationCreatedOn`
and `Configure(c => ...)` for anything else on the context.

`PluginStage` has the platform's stage numbers, including `MainOperation` for the plug-in of a custom API. The
plug-in runtime (`D365Tools.Runtime.Plugins`) declares an enum of the same name that is compiled into every plug-in
assembly, so this library cannot share it. A test file that imports both namespaces aliases the test enum:

```csharp
using TestStage = D365Tools.Testing.PluginStage;

var context = new PluginContextBuilder().Message("acme_CalculateScore").Stage(TestStage.MainOperation).Build();
```

Defaults: post-operation, synchronous, depth 1, fresh random ids, initiating user equal to the user, creation time
equal to now (UTC).

### Parent contexts

A parent context models a plug-in that triggered another operation. The child's depth is the parent's plus one and
it inherits the parent's correlation id, unless you set them.

```csharp
var context = new PluginContextBuilder()
    .Message("Update")
    .ParentContext(parent => parent
        .Message("Create")
        .ParentContext(grandParent => grandParent.Message("Delete")))
    .Build();
// context.Depth == 3, context.ParentContext.ParentContext.MessageName == "Delete"
```

## Run a plug-in

```csharp
var service = Substitute.For<IOrganizationService>();

var result = PluginRunner.Execute<MyPlugin>(context, service, unsecureConfiguration: "a", secureConfiguration: "b");

result.ThrowIfFailed();                              // or inspect result.Exception
Assert.AreEqual("Contoso", ((Account)result.Target!).Name);
Assert.AreEqual("done", result.OutputParameters["Result"]);
result.Provider.Tracing.AssertContains("updated");
```

The runner calls the constructor with two strings, then with one string, then the parameterless one. An exception
thrown by the plug-in is captured in `result.Exception`.

## The services

`FakeServiceProvider` serves the context (under every context interface version), `ITracingService`,
`IOrganizationServiceFactory`, `IServiceEndpointNotificationService` and the telemetry `ILogger`. Replace or add
services with `Add<T>(...)`.

- `RecordingTracingService`: `Lines`, `Contains`, `AssertContains`, `AssertDoesNotContain`, `AssertLineCount`.
- `RecordingOrganizationServiceFactory`: returns the supplied `IOrganizationService` (or one per user id) and
  records every request. `AssertRequestedForUser(id)` and `AssertRequestedForSystem()` verify `AsUser` and
  `AsSystem` behaviour; a request without a user id is the system user.
- `RecordingNotificationService`: `Calls` with the endpoint and context; `Response` is returned to the plug-in.
- `RecordingLogger`: `Entries` (level, event id, exception, message), `Metrics`, `CustomProperties`,
  `ExecutedOperations`.

Assertion helpers throw `FakeAssertionException`, which every test framework reports as a failure.

```csharp
var factory = new RecordingOrganizationServiceFactory(service);
var provider = new FakeServiceProvider(context, service);
PluginRunner.Execute<MyPlugin>(provider);
provider.Factory.AssertRequestedForUser(context.UserId);
```

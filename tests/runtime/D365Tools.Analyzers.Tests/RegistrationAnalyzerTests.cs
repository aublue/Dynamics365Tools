// SPDX-License-Identifier: MIT

using System.Threading.Tasks;
using D365Tools.Analyzers.Registration;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Testing;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Analyzers.Tests;

/// <summary>Shared source shape: one plug-in class with the given registration attributes.</summary>
internal static class Registration
{
    public static string Source(string attributes, string declaration = "public sealed class Sample : IPlugin") =>
        $$"""
        using System;
        using D365Tools.Runtime.Plugins;
        using Microsoft.Xrm.Sdk;

        {{attributes}}
        {{declaration}}
        {
            public void Execute(IServiceProvider serviceProvider) { }
        }
        """;

    public static Task Verify<TAnalyzer>(string attributes)
        where TAnalyzer : DiagnosticAnalyzer, new() =>
        Harness.VerifyAsync<TAnalyzer>(Source(attributes));

    public static DiagnosticResult Expect(string id, params object[] arguments) =>
        new DiagnosticResult(id, Microsoft.CodeAnalysis.DiagnosticSeverity.Error).WithLocation(0).WithArguments(arguments);
}

[TestClass]
public sealed class AsyncStepStageAnalyzerTests
{
    [TestMethod]
    public Task AsyncInPreOperation_Reported() =>
        Registration.Verify<AsyncStepStageAnalyzer>("""[{|D365T007:PluginStep(PluginMessage.Update, "account", PluginStage.PreOperation, PluginMode.Asynchronous)|}]""");

    [TestMethod]
    public Task AsyncMessageOnlyInPreValidation_ReportedWithDescription() =>
        Harness.VerifyExpectedAsync<AsyncStepStageAnalyzer>(
            Registration.Source("""[{|#0:PluginStep("acme_Run", PluginStage.PreValidation, PluginMode.Asynchronous)|}]"""),
            Registration.Expect("D365T007", "acme_Run (no table) (stage 10)"));

    [TestMethod]
    public Task AsyncInPostOperation_AndSyncInPreOperation_Allowed() =>
        Registration.Verify<AsyncStepStageAnalyzer>("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, PluginMode.Asynchronous)]
            [PluginStep(PluginMessage.Update, "account", PluginStage.PreOperation)]
            """);

    [TestMethod]
    public Task GeneratedCode_NotAnalyzed() =>
        Harness.VerifyFileAsync<AsyncStepStageAnalyzer>(
            "Sample.g.cs",
            Registration.Source("""[PluginStep(PluginMessage.Update, "account", PluginStage.PreOperation, PluginMode.Asynchronous)]"""));

    [TestMethod]
    public Task OtherAttributesAndPlainClasses_Ignored() =>
        Harness.VerifyAsync<AsyncStepStageAnalyzer>("""
            using System;

            [Obsolete]
            public sealed class Plain { }
            """);
}

[TestClass]
public sealed class FilteringAttributesAnalyzerTests
{
    [TestMethod]
    public Task FilteringOnCreate_Reported() =>
        Harness.VerifyExpectedAsync<FilteringAttributesAnalyzer>(
            Registration.Source("""[{|#0:PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation, FilteringAttributes = new[] { "name" })|}]"""),
            Registration.Expect("D365T008", "Create account (stage 40)"));

    [TestMethod]
    public Task FilteringOnUpdate_AndEmptyOrNullOnOthers_Allowed() =>
        Registration.Verify<FilteringAttributesAnalyzer>("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, FilteringAttributes = new[] { "name" })]
            [PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation, FilteringAttributes = new string[0])]
            [PluginStep(PluginMessage.Delete, "account", PluginStage.PostOperation, FilteringAttributes = null)]
            """);
}

[TestClass]
public sealed class ImageAvailabilityAnalyzerTests
{
    [TestMethod]
    public Task PreImageOnCreate_Reported() =>
        Harness.VerifyExpectedAsync<ImageAvailabilityAnalyzer>(
            Registration.Source("""
                [PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation)]
                [{|#0:PluginImage("PreImage", PluginImageType.Pre, "name")|}]
                """),
            Registration.Expect("D365T009", "PreImage", "Create account (stage 40)"));

    [TestMethod]
    public Task BothOnCreate_Reported() =>
        Registration.Verify<ImageAvailabilityAnalyzer>("""
            [PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation, Name = "create")]
            [{|D365T009:PluginImage("Image", PluginImageType.Both, "name")|}]
            """);

    [TestMethod]
    public Task PostImageOnDelete_Reported() =>
        Registration.Verify<ImageAvailabilityAnalyzer>("""
            [PluginStep(PluginMessage.Delete, "account", PluginStage.PostOperation)]
            [{|D365T009:PluginImage("PostImage", PluginImageType.Post, "name")|}]
            """);

    [TestMethod]
    public Task PostImageBeforePostOperation_Reported() =>
        Registration.Verify<ImageAvailabilityAnalyzer>("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PreOperation)]
            [{|D365T009:PluginImage("PostImage", PluginImageType.Post, "name")|}]
            """);

    [TestMethod]
    public Task ValidImages_Allowed() =>
        Registration.Verify<ImageAvailabilityAnalyzer>("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            [PluginStep(PluginMessage.Delete, "account", PluginStage.PreOperation)]
            [PluginImage("PreImage", PluginImageType.Pre, "name")]
            """);

    [TestMethod]
    public Task PostImageOnCreatePostOperation_Allowed() =>
        Registration.Verify<ImageAvailabilityAnalyzer>("""
            [PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation)]
            [PluginImage("PostImage", PluginImageType.Post, "name")]
            """);

    [TestMethod]
    public Task ImageBoundToOtherStep_OnlyCheckedAgainstThatStep() =>
        Registration.Verify<ImageAvailabilityAnalyzer>("""
            [PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation, Name = "create")]
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, Name = "update")]
            [PluginImage("PreImage", PluginImageType.Pre, "name", Step = "update")]
            """);
}

[TestClass]
public sealed class StepTableAnalyzerTests
{
    [TestMethod]
    public Task TableBoundMessageWithoutTable_Reported() =>
        Harness.VerifyExpectedAsync<StepTableAnalyzer>(
            Registration.Source("""[{|#0:PluginStep(PluginMessage.Update, PluginStage.PostOperation)|}]"""),
            Registration.Expect("D365T010", "Update"));

    [TestMethod]
    [DataRow("Assign")]
    [DataRow("Create")]
    [DataRow("Delete")]
    [DataRow("GrantAccess")]
    [DataRow("Merge")]
    [DataRow("ModifyAccess")]
    [DataRow("Retrieve")]
    [DataRow("RetrieveMultiple")]
    [DataRow("RevokeAccess")]
    [DataRow("SetState")]
    [DataRow("SetStateDynamicEntity")]
    [DataRow("Update")]
    [DataRow("Upsert")]
    public Task EveryTableBoundMessage_NeedsATable(string message) =>
        Registration.Verify<StepTableAnalyzer>("[{|D365T010:PluginStep(\"" + message + "\", PluginStage.PostOperation)|}]");

    [TestMethod]
    public Task EmptyTable_Reported() =>
        Registration.Verify<StepTableAnalyzer>("""[{|D365T010:PluginStep(PluginMessage.SetState, "", PluginStage.PostOperation)|}]""");

    [TestMethod]
    public Task MessageOnlySteps_Allowed() =>
        Registration.Verify<StepTableAnalyzer>("""
            [PluginStep(PluginMessage.Associate, PluginStage.PostOperation)]
            [PluginStep("acme_Calculate", PluginStage.PostOperation)]
            [PluginStep(null, PluginStage.PreOperation)]
            [PluginStep(PluginMessage.Update, "account", PluginStage.PreOperation)]
            """);
}

[TestClass]
public sealed class DuplicateStepAnalyzerTests
{
    [TestMethod]
    public Task SameMessageTableStage_ReportedOnTheSecond() =>
        Harness.VerifyExpectedAsync<DuplicateStepAnalyzer>(
            Registration.Source("""
                [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
                [{|#0:PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, PluginMode.Asynchronous)|}]
                """),
            Registration.Expect("D365T011", "Update account (stage 40)"));

    [TestMethod]
    public Task DifferentMessageTableOrStage_Allowed() =>
        Registration.Verify<DuplicateStepAnalyzer>("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            [PluginStep(PluginMessage.Update, "contact", PluginStage.PostOperation)]
            [PluginStep(PluginMessage.Update, "account", PluginStage.PreOperation)]
            [PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation)]
            """);
}

[TestClass]
public sealed class StepOptionsAnalyzerTests
{
    private static Task Expect(string step, string description, string problem) =>
        Harness.VerifyExpectedAsync<StepOptionsAnalyzer>(
            Registration.Source("[{|#0:" + step + "|}]"),
            Registration.Expect("D365T012", description, problem));

    [TestMethod]
    public Task AutoDeleteOnSyncStep_Reported() =>
        Expect("""PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, AsyncAutoDelete = true)""", "Update account (stage 40)", StepOptionsAnalyzer.AutoDelete);

    [TestMethod]
    public Task RunAsUserWithoutKey_Reported() =>
        Expect("""PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, RunAs = PluginRunAs.User)""", "Update account (stage 40)", StepOptionsAnalyzer.UserKeyMissing);

    [TestMethod]
    public Task RunAsUserWithEmptyKey_Reported() =>
        Expect("""PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, RunAs = PluginRunAs.User, RunAsUserKey = "")""", "Update account (stage 40)", StepOptionsAnalyzer.UserKeyMissing);

    [TestMethod]
    public Task KeyWithoutRunAsUser_Reported() =>
        Expect("""PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, RunAs = PluginRunAs.System, RunAsUserKey = "integration")""", "Update account (stage 40)", StepOptionsAnalyzer.UserKeyUnused);

    [TestMethod]
    public Task MainOperationStep_Reported() =>
        Expect("""PluginStep("acme_Run", PluginStage.MainOperation)""", "acme_Run (no table) (stage 30)", StepOptionsAnalyzer.MainOperation);

    [TestMethod]
    public Task ConsistentOptions_Allowed() =>
        Registration.Verify<StepOptionsAnalyzer>("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, PluginMode.Asynchronous, AsyncAutoDelete = true)]
            [PluginStep(PluginMessage.Create, "account", PluginStage.PostOperation, RunAs = PluginRunAs.User, RunAsUserKey = "integration")]
            [PluginStep(PluginMessage.Delete, "account", PluginStage.PreOperation, RunAs = PluginRunAs.System)]
            """);
}

[TestClass]
public sealed class ImageDeclarationAnalyzerTests
{
    [TestMethod]
    public Task UnknownStep_Reported() =>
        Harness.VerifyExpectedAsync<ImageDeclarationAnalyzer>(
            Registration.Source("""
                [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, Name = "update")]
                [{|#0:PluginImage("PreImage", PluginImageType.Pre, "name", Step = "other")|}]
                """),
            Registration.Expect("D365T013", "PreImage", ImageDeclarationAnalyzer.UnknownStep));

    [TestMethod]
    public Task NoColumns_Reported() =>
        Harness.VerifyExpectedAsync<ImageDeclarationAnalyzer>(
            Registration.Source("""
                [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
                [{|#0:PluginImage("PreImage", PluginImageType.Pre)|}]
                """),
            Registration.Expect("D365T013", "PreImage", ImageDeclarationAnalyzer.NoColumns));

    [TestMethod]
    public Task KnownStepAndColumns_Allowed() =>
        Registration.Verify<ImageDeclarationAnalyzer>("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation, Name = "update")]
            [PluginStep(PluginMessage.Delete, "account", PluginStage.PreOperation, Name = "delete")]
            [PluginImage("PreImage", PluginImageType.Pre, "name", Step = "update")]
            [PluginImage("PostImage", PluginImageType.Post, "name")]
            """);
}

[TestClass]
public sealed class RegistrationTargetAnalyzerTests
{
    private static Task Run(string attributes, string declaration) =>
        Harness.VerifyAsync<RegistrationTargetAnalyzer>(Registration.Source(attributes, declaration));

    [TestMethod]
    public Task StepOnNonPlugin_ReportedWithName() =>
        Harness.VerifyExpectedAsync<RegistrationTargetAnalyzer>(
            Registration.Source("""[PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]""", "public sealed class {|#0:Helper|}"),
            Registration.Expect("D365T014", "Helper"));

    [TestMethod]
    public Task ImageOnlyOnNonPlugin_Reported() =>
        Run("""[PluginImage("PreImage", PluginImageType.Pre, "name")]""", "public sealed class {|D365T014:Helper|}");

    [TestMethod]
    public Task CustomApiOnNonPlugin_Reported() =>
        Run("""[CustomApi("acme_Run")]""", "public sealed class {|D365T014:Helper|}");

    [TestMethod]
    public Task PluginAndDerivedPlugin_Allowed() =>
        Harness.VerifyAsync<RegistrationTargetAnalyzer>("""
            using System;
            using D365Tools.Runtime.Plugins;
            using Microsoft.Xrm.Sdk;

            public abstract class Base : IPlugin
            {
                public void Execute(IServiceProvider serviceProvider) { }
            }

            [CustomApi("acme_Run")]
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            public sealed class Derived : Base { }

            public sealed class Plain { }
            """);
}

[TestClass]
public sealed class PartialPluginAnalyzerTests
{
    private static Task Run(string source) =>
        Harness.VerifyAsync<PartialPluginAnalyzer>("using D365Tools.Runtime.Plugins;\n\n" + source);

    [TestMethod]
    public Task StepOnNonPartialPlugin_ReportedWithName() =>
        Harness.VerifyExpectedAsync<PartialPluginAnalyzer>(
            """
            using D365Tools.Runtime.Plugins;

            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            public sealed class {|#0:AccountPlugin|} : PluginBase { }
            """,
            Registration.Expect("D365T015", "AccountPlugin"));

    [TestMethod]
    public Task CustomApiOnNonPartialPlugin_Reported() =>
        Run("""
            [CustomApi("acme_Run")]
            public sealed class {|D365T015:ApiPlugin|} : PluginBase { }
            """);

    [TestMethod]
    public Task IndirectPluginBase_Reported() =>
        Run("""
            public abstract class ProjectPluginBase : PluginBase { }

            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            public sealed class {|D365T015:AccountPlugin|} : ProjectPluginBase { }
            """);

    [TestMethod]
    public Task NonPartialContainer_GenericOrNonClassContainer_Reported() =>
        Run("""
            public class Outer
            {
                [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
                public partial class {|D365T015:Inner|} : PluginBase { }
            }

            public partial struct Holder
            {
                [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
                public partial class {|D365T015:Inner|} : PluginBase { }
            }

            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            public partial class {|D365T015:Generic|}<T> : PluginBase { }

            public partial record Entry
            {
                [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
                public partial class {|D365T015:Inner|} : PluginBase { }
            }
            """);

    [TestMethod]
    public Task PartialPlugins_Allowed() =>
        Run("""
            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            public sealed partial class AccountPlugin : PluginBase { }

            public partial class Outer
            {
                [CustomApi("acme_Run")]
                public sealed partial class Inner : PluginBase { }
            }
            """);

    [TestMethod]
    public Task WithoutStepsOrPluginBase_NotReported() =>
        Run("""
            [PluginImage("PreImage", PluginImageType.Pre, "name")]
            public sealed class ImagesOnly : PluginBase { }

            [PluginStep(PluginMessage.Update, "account", PluginStage.PostOperation)]
            public sealed class Plain : Microsoft.Xrm.Sdk.IPlugin
            {
                public void Execute(System.IServiceProvider serviceProvider) { }
            }

            public sealed class Unregistered : PluginBase { }
            """);
}

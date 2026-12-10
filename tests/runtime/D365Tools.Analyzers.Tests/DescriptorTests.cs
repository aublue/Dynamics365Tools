// SPDX-License-Identifier: MIT

using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using D365Tools.Analyzers.Registration;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Analyzers.Tests;

[TestClass]
public sealed class DescriptorTests
{
    private static readonly DiagnosticAnalyzer[] Analyzers =
    [
        new EarlyBoundAnalyzer(),
        new PluginContextAnalyzer(),
        new ColumnSetAnalyzer(),
        new ServiceCallInLoopAnalyzer(),
        new StatelessPluginAnalyzer(),
        new PluginForbiddenApiAnalyzer(),
        new AsyncStepStageAnalyzer(),
        new FilteringAttributesAnalyzer(),
        new ImageAvailabilityAnalyzer(),
        new StepTableAnalyzer(),
        new DuplicateStepAnalyzer(),
        new StepOptionsAnalyzer(),
        new ImageDeclarationAnalyzer(),
        new RegistrationTargetAnalyzer(),
        new PartialPluginAnalyzer(),
    ];

    private static IEnumerable<DiagnosticDescriptor> All => Analyzers.SelectMany(a => a.SupportedDiagnostics);

    [TestMethod]
    public void EachAnalyzerOwnsExactlyOneRule_WithSequentialIds()
    {
        var ids = Analyzers.Select(a => a.SupportedDiagnostics.Single().Id).ToArray();

        CollectionAssert.AreEqual(new[] { "D365T001", "D365T002", "D365T003", "D365T004", "D365T005", "D365T006", "D365T007", "D365T008", "D365T009", "D365T010", "D365T011", "D365T012", "D365T013", "D365T014", "D365T015" }, ids);
    }

    [TestMethod]
    public void AllRules_AreEnabledByDefault_InTheDataverseCategory()
    {
        foreach (var descriptor in All)
        {
            Assert.IsTrue(descriptor.IsEnabledByDefault, descriptor.Id);
            Assert.AreEqual("Dataverse", descriptor.Category, descriptor.Id);
            Assert.IsFalse(string.IsNullOrWhiteSpace(descriptor.Title.ToString(CultureInfo.InvariantCulture)), descriptor.Id);
        }
    }

    [TestMethod]
    public void LoopRuleIsWarning_AllOthersAreErrors()
    {
        foreach (var descriptor in All)
        {
            var expected = descriptor.Id == "D365T004" ? DiagnosticSeverity.Warning : DiagnosticSeverity.Error;
            Assert.AreEqual(expected, descriptor.DefaultSeverity, descriptor.Id);
        }
    }

    [TestMethod]
    [DataRow("D365T001", "Fields")]
    [DataRow("D365T002", "GetTarget<T>()")]
    [DataRow("D365T003", "explicit columns")]
    [DataRow("D365T004", "one query")]
    [DataRow("D365T005", "readonly")]
    [DataRow("D365T006", "Custom API")]
    [DataRow("D365T007", "PluginStage.PostOperation")]
    [DataRow("D365T008", "Remove FilteringAttributes")]
    [DataRow("D365T009", "Change the image type")]
    [DataRow("D365T010", "EntityLogicalName")]
    [DataRow("D365T011", "Remove the duplicate")]
    [DataRow("D365T012", "{1}")]
    [DataRow("D365T013", "{1}")]
    [DataRow("D365T014", "PluginBase")]
    [DataRow("D365T015", "partial class")]
    public void Messages_NameTheFix(string id, string fragment)
    {
        var message = All.Single(d => d.Id == id).MessageFormat.ToString(CultureInfo.InvariantCulture);

        StringAssert.Contains(message, fragment);
    }

    [TestMethod]
    public void ForbiddenApiMessage_TakesTheApiName()
    {
        var message = All.Single(d => d.Id == "D365T006").MessageFormat.ToString(CultureInfo.InvariantCulture);

        StringAssert.StartsWith(message, "{0} ");
    }
}

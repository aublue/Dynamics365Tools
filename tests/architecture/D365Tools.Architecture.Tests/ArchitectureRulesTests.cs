// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Architecture.Tests;

[TestClass]
public sealed class ArchitectureRulesTests
{
    private static string FixtureRoot(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    private static System.Collections.Generic.IReadOnlyList<ProjectModel> LoadFixture(string name) =>
        ProjectLoader.LoadAll(FixtureRoot(name), "*.csproj.fixture");

    [TestMethod]
    public void SdkConflicts_ConditionalReferencesPerTargetFramework_AreAllowed()
    {
        var projects = LoadFixture("ok-multitarget");

        Assert.AreEqual(2, projects.Count);
        Assert.IsEmpty(ArchitectureRules.FindSdkConflicts(projects));
        Assert.IsEmpty(ArchitectureRules.FindCoreAssembliesOnModernTargets(projects));
    }

    [TestMethod]
    public void SdkConflicts_BothPackagesInOneGraph_AreReported()
    {
        var projects = LoadFixture("conflict");

        var violations = ArchitectureRules.FindSdkConflicts(projects).ToList();

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "App.csproj.fixture", StringComparison.Ordinal);
        StringAssert.Contains(violations[0], "(net11.0)", StringComparison.Ordinal);
    }

    [TestMethod]
    public void ModernTargets_CoreAssemblies_AreReported()
    {
        var violations = ArchitectureRules.FindCoreAssembliesOnModernTargets(LoadFixture("conflict")).ToList();

        Assert.IsTrue(violations.Exists(v => v.Contains("Lib.csproj.fixture", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Licenses_MitReferencingAgpl_IsReported()
    {
        var root = FixtureRoot("license-bad");

        var violations = ArchitectureRules.FindLicenseViolations(root, LoadFixture("license-bad")).ToList();

        Assert.HasCount(1, violations);
        StringAssert.Contains(violations[0], "Lib.csproj.fixture", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Licenses_AgplReferencingMit_IsAllowed()
    {
        var root = FixtureRoot("license-ok");

        Assert.IsEmpty(ArchitectureRules.FindLicenseViolations(root, LoadFixture("license-ok")));
    }

    [TestMethod]
    public void Condition_UnknownExpression_AppliesToEveryTargetFramework()
    {
        var item = new ReferenceItem("X", "'$(Configuration)' == 'Debug'");

        Assert.IsTrue(item.AppliesTo("net462"));
        Assert.IsTrue(item.AppliesTo("net11.0"));
    }

    [TestMethod]
    public void Condition_Equality_AppliesOnlyToMatchingTargetFramework()
    {
        var item = new ReferenceItem("X", "'$(TargetFramework)' == 'net462'");

        Assert.IsTrue(item.AppliesTo("net462"));
        Assert.IsFalse(item.AppliesTo("net11.0"));
    }

    [TestMethod]
    public void RepositoryRoot_UnknownLocation_Throws()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => ProjectLoader.FindRepositoryRoot(Path.GetTempPath()));
    }

    [TestMethod]
    public void Repository_HasNoArchitectureViolations()
    {
        var root = ProjectLoader.FindRepositoryRoot(AppContext.BaseDirectory);
        var projects = ProjectLoader.LoadAll(root);

        Assert.IsNotEmpty(projects);
        Assert.IsEmpty(ArchitectureRules.FindSdkConflicts(projects));
        Assert.IsEmpty(ArchitectureRules.FindCoreAssembliesOnModernTargets(projects));
        Assert.IsEmpty(ArchitectureRules.FindLicenseViolations(root, projects));
    }
}

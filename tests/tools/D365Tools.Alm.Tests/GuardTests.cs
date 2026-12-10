// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Alm.Tests.TestSupport;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Alm.Tests;

[TestClass]
public sealed class GuardTests
{
    private static ConnectionProfile Profile(EnvironmentType type) => new()
    {
        Name = "target",
        EnvironmentUrl = new Uri("https://contoso.crm4.dynamics.com/"),
        EnvironmentType = type,
        Authentication = new AuthenticationSettings { Kind = AuthenticationKind.DeviceCode },
    };

    [TestMethod]
    [DataRow(AlmOperation.Export)]
    [DataRow(AlmOperation.Diff)]
    [DataRow(AlmOperation.Deploy)]
    [DataRow(AlmOperation.Push)]
    [DataRow(AlmOperation.Lock)]
    public void Dev_AllowsEveryOperation(AlmOperation operation) =>
        EnvironmentGuard.Require(Profile(EnvironmentType.Dev), operation, allowNonDev: false);

    [TestMethod]
    [DataRow(EnvironmentType.Test, AlmOperation.Deploy)]
    [DataRow(EnvironmentType.Prod, AlmOperation.Deploy)]
    [DataRow(EnvironmentType.Build, AlmOperation.Deploy)]
    [DataRow(EnvironmentType.Test, AlmOperation.Push)]
    [DataRow(EnvironmentType.Prod, AlmOperation.Push)]
    [DataRow(EnvironmentType.Prod, AlmOperation.Lock)]
    public void WritingOperations_AreRefusedOutsideDev_EvenWhenAllowed(EnvironmentType type, AlmOperation operation)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => EnvironmentGuard.Require(Profile(type), operation, allowNonDev: true));

        Assert.AreEqual("alm.guard.environmentNotAllowed", error.ErrorCode);
        Assert.AreEqual("target", error.Argument("name"));
        Assert.AreEqual(type.ToString(), error.Argument("type"));
        Assert.AreEqual(operation.ToString(), error.Argument("operation"));
    }

    [TestMethod]
    [DataRow(EnvironmentType.Test, AlmOperation.Export)]
    [DataRow(EnvironmentType.Prod, AlmOperation.Diff)]
    public void ReadOnlyOperations_NeedTheExplicitAllowOutsideDev(EnvironmentType type, AlmOperation operation)
    {
        Assert.ThrowsExactly<D365Exception>(() => EnvironmentGuard.Require(Profile(type), operation, allowNonDev: false));

        EnvironmentGuard.Require(Profile(type), operation, allowNonDev: true);
    }

    [TestMethod]
    public void IsReadOnly_OnlyForExportAndDiff()
    {
        Assert.IsTrue(EnvironmentGuard.IsReadOnly(AlmOperation.Export));
        Assert.IsTrue(EnvironmentGuard.IsReadOnly(AlmOperation.Diff));
        Assert.IsFalse(EnvironmentGuard.IsReadOnly(AlmOperation.Deploy));
        Assert.IsFalse(EnvironmentGuard.IsReadOnly(AlmOperation.Push));
        Assert.IsFalse(EnvironmentGuard.IsReadOnly(AlmOperation.Lock));
    }

    [TestMethod]
    public void NullProfile_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => EnvironmentGuard.Require(null!, AlmOperation.Export, allowNonDev: false));
}

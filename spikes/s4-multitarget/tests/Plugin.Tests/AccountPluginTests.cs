// SPDX-License-Identifier: AGPL-3.0-only
using System;
using Microsoft.Xrm.Sdk;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;
using S4.EarlyBound;

namespace S4.Plugin.Tests;

[TestClass]
public sealed class AccountPluginTests
{
    private static IServiceProvider ProviderFor(Entity target)
    {
        var parameters = new ParameterCollection { { "Target", target } };
        var context = Substitute.For<IPluginExecutionContext>();
        context.InputParameters.Returns(parameters);
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IPluginExecutionContext)).Returns(context);
        return provider;
    }

    [TestMethod]
    public void Validate_NegativeRevenue_IsInvalid()
    {
        var result = AccountPlugin.Validate(new Account { Revenue = new Money(-1) });
        Assert.IsFalse(result.IsValid);
        Assert.AreEqual("account.revenue.negative", result.ErrorKey);
    }

    [TestMethod]
    public void Execute_TrimsName()
    {
        var target = new Entity(Account.EntityLogicalName) { [Account.Fields.Name] = "  Contoso  " };
        new AccountPlugin().Execute(ProviderFor(target));
        Assert.AreEqual("Contoso", target[Account.Fields.Name]);
    }

    [TestMethod]
    public void Execute_NegativeRevenue_Throws()
    {
        var target = new Entity(Account.EntityLogicalName) { [Account.Fields.Revenue] = new Money(-5) };
        var ex = Assert.ThrowsExactly<InvalidPluginExecutionException>(() => new AccountPlugin().Execute(ProviderFor(target)));
        Assert.AreEqual("account.revenue.negative", ex.Message);
    }

    [TestMethod]
    public void TryGetName_Blank_ReturnsFalse()
    {
        Assert.IsFalse(AccountPlugin.TryGetName(new Account { Name = " " }, out _));
    }
}

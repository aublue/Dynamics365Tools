// SPDX-License-Identifier: MIT

using %%ModelNamespace%%;
using D365Tools.Testing;
using D365Tools.Testing.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace %%TestsNamespace%%;

[TestClass]
public sealed class %%Class%%Tests
{
    private static PluginContextBuilder RegisteredApi()
    {
        return new PluginContextBuilder()
            .Message(%%Request%%.MessageName)
            .Configure(c => c.Stage = (int)D365Tools.Runtime.Plugins.PluginStage.MainOperation);
    }

    [TestMethod]
    public void Execute_WithTheMessageOfTheApi_Succeeds()
    {
        var result = PluginRunner.Execute<%%Class%%>(RegisteredApi().Build(), new InMemoryOrganizationService());

        result.ThrowIfFailed();
    }

    [TestMethod]
    public void Execute_WithAnotherMessage_IsRejected()
    {
        var context = RegisteredApi().Message("other_Message").Build();

        var result = PluginRunner.Execute<%%Class%%>(context, new InMemoryOrganizationService());

        Assert.IsFalse(result.Succeeded);
    }
}

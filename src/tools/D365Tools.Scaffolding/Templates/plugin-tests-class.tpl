// SPDX-License-Identifier: MIT

%%TestUsings%%using %%ModelNamespace%%;
using D365Tools.Runtime.Plugins;
using D365Tools.Testing;
using D365Tools.Testing.Data;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using TestStage = D365Tools.Testing.PluginStage;

namespace %%TestsNamespace%%;

[TestClass]
public sealed class %%Class%%Tests
{
    private static PluginContextBuilder RegisteredStep()
    {
        return new PluginContextBuilder()
            .Message(PluginMessage.%%Message%%)
            .Stage(TestStage.%%Stage%%)%%ModeTest%%
            .Target(%%TestTarget%%);
    }

    [TestMethod]
    public void Execute_AtTheRegisteredStep_Succeeds()
    {
        var result = PluginRunner.Execute<%%Class%%>(RegisteredStep().Build(), new InMemoryOrganizationService());

        result.ThrowIfFailed();
    }

    [TestMethod]
    public void Execute_AtAnotherStage_IsRejected()
    {
        var context = RegisteredStep().Stage(TestStage.%%OtherStage%%).Build();

        var result = PluginRunner.Execute<%%Class%%>(context, new InMemoryOrganizationService());

        Assert.IsFalse(result.Succeeded);
    }
}

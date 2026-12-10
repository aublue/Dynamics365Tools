// SPDX-License-Identifier: AGPL-3.0-only

using D365Tools.Runtime.I18n;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class ExitCodesTests
{
    [TestMethod]
    [DataRow("cli.usage.invalid", 2)]
    [DataRow("cli.usage.secretReference", 2)]
    [DataRow("connection.guard.productionWriteNotAllowed", 4)]
    [DataRow("configdata.guard.environmentNotAllowed", 4)]
    [DataRow("connection.authentication.failed", 3)]
    [DataRow("connection.authentication.kindUnsupported", 3)]
    [DataRow("connection.secret.notFound", 3)]
    [DataRow("connection.certificate.notFound", 3)]
    [DataRow("connection.federatedToken.unreadable", 3)]
    [DataRow("connection.tokenCache.keyringUnavailable", 3)]
    [DataRow("connection.profile.notFound", 1)]
    [DataRow("connection.dataverse.connectFailed", 1)]
    [DataRow("scaffold.name.notPascalCase", 2)]
    [DataRow("scaffold.file.exists", 1)]
    [DataRow("cli.profile.exists", 1)]
    [DataRow("cli.unexpected", 1)]
    [DataRow("other.thing", 1)]
    public void For_Key_MapsToDocumentedExitCode(string key, int expected)
    {
        Assert.AreEqual(expected, ExitCodes.For(new TranslationKey(key)));
    }

    [TestMethod]
    public void Constants_AreStable()
    {
        Assert.AreEqual(0, ExitCodes.Success);
        Assert.AreEqual(1, ExitCodes.Failure);
        Assert.AreEqual(2, ExitCodes.Usage);
        Assert.AreEqual(3, ExitCodes.Authentication);
        Assert.AreEqual(4, ExitCodes.Forbidden);
    }
}

// SPDX-License-Identifier: MIT

using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using NSubstitute;

namespace D365Tools.Runtime.Plugins.Tests;

[TestClass]
public sealed class LanguageTests
{
    [TestMethod]
    [DataRow(1031, "de")]
    [DataRow(1033, "en")]
    [DataRow(1036, "fr")]
    [DataRow(1040, "it")]
    [DataRow(1043, "nl")]
    [DataRow(1046, "pt-BR")]
    [DataRow(2057, "en-GB")]
    [DataRow(2070, "pt-PT")]
    [DataRow(3079, "de-AT")]
    [DataRow(3082, "es")]
    public void FromLcid_KnownIds(int lcid, string tag)
    {
        Assert.AreEqual(tag, LanguageTags.FromLcid(lcid));
    }

    [TestMethod]
    public void FromLcid_UnknownId_IsNull()
    {
        Assert.IsNull(LanguageTags.FromLcid(0));
        Assert.IsNull(LanguageTags.FromLcid(1041));
    }

    [TestMethod]
    public void GetLanguage_ReadsOnceAndCaches()
    {
        var user = Guid.NewGuid();
        var service = Substitute.For<IOrganizationService>();
        var settings = new Entity("usersettings", user);
        settings.Attributes["uilanguageid"] = 3079;
        service.Retrieve("usersettings", user, Arg.Any<ColumnSet>()).Returns(settings);
        var lookups = 0;
        var provider = new UserSettingsLanguageProvider(() =>
        {
            lookups++;
            return service;
        }, user, Substitute.For<IPluginLog>());

        Assert.AreEqual(0, lookups);
        Assert.AreEqual("de-AT", provider.GetLanguage());
        Assert.AreEqual("de-AT", provider.GetLanguage());
        Assert.AreEqual(1, lookups);
        service.Received(1).Retrieve("usersettings", user, Arg.Is<ColumnSet>(c => !c.AllColumns && c.Columns.Count == 1));
    }

    [TestMethod]
    public void GetLanguage_FailureIsCachedAndLogged()
    {
        var user = Guid.NewGuid();
        var log = Substitute.For<IPluginLog>();
        var lookups = 0;
        var provider = new UserSettingsLanguageProvider(() =>
        {
            lookups++;
            throw new InvalidOperationException("down");
        }, user, log);

        Assert.IsNull(provider.GetLanguage());
        Assert.IsNull(provider.GetLanguage());

        Assert.AreEqual(1, lookups);
        log.Received(1).LogWarning(
            "plugin.languageUnavailable",
            Arg.Is<Exception>(e => e.Message == "down"),
            Arg.Is<LogProperty[]>(p => p.Length == 1 && p[0].Name == "userId" && (Guid)p[0].Value! == user));
    }

    [TestMethod]
    public void GetLanguage_NonNumericValue_IsNull()
    {
        var service = Substitute.For<IOrganizationService>();
        var settings = new Entity("usersettings");
        settings.Attributes["uilanguageid"] = "1031";
        service.Retrieve(default!, default, default!).ReturnsForAnyArgs(settings);

        Assert.IsNull(new UserSettingsLanguageProvider(() => service, Guid.NewGuid(), Substitute.For<IPluginLog>()).GetLanguage());
    }

    [TestMethod]
    public void Constructor_NullArguments_Throw()
    {
        var log = Substitute.For<IPluginLog>();

        Assert.ThrowsExactly<ArgumentNullException>(() => new UserSettingsLanguageProvider(null!, Guid.Empty, log));
        Assert.ThrowsExactly<ArgumentNullException>(() => new UserSettingsLanguageProvider(() => null!, Guid.Empty, null!));
    }
}

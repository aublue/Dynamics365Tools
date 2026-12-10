// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using D365Tools.Connection.Platform;
using D365Tools.Mcp.Configuration;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Tests.Configuration;

[TestClass]
public sealed class SettingsParserTests
{
    private static McpSettings Parse(string[] args, Dictionary<string, string>? environment = null)
    {
        var variables = environment ?? [];
        return SettingsParser.Parse(args, new ProcessEnvironmentVariables(name => variables.GetValueOrDefault(name)));
    }

    private static string ErrorOf(string[] args, Dictionary<string, string>? environment = null) =>
        Assert.ThrowsExactly<D365Exception>(() => Parse(args, environment)).ErrorCode;

    [TestMethod]
    public void Parse_OnlyProfile_UsesSafeDefaults()
    {
        var settings = Parse(["--profile", "dev"]);

        Assert.AreEqual("dev", settings.ProfileName);
        CollectionAssert.AreEquivalent(new[] { Toolset.Data }, settings.Toolsets.ToArray());
        Assert.IsFalse(settings.AllowWrite);
        Assert.IsFalse(settings.AllowProductionWrite);
        Assert.AreEqual(50, settings.RowLimit);
        Assert.AreEqual(20_000, settings.ResponseBudget);
        Assert.IsFalse(settings.Access.IsTableAllowed("annotation"));
        Assert.IsTrue(settings.Access.IsColumnDenied("systemuser", "adx_password"));
        Assert.IsTrue(settings.Access.IsTableAllowed("account"));
        Assert.IsNull(settings.MetadataSnapshot);
        Assert.AreEqual(900, settings.MetadataTtl);
        Assert.IsFalse(settings.MetadataDiskCache);
        Assert.IsTrue(settings.ValidateQueries);
        Assert.AreEqual(30, settings.WriteRateLimit);
    }

    [TestMethod]
    [DataRow("1", 1)]
    [DataRow("600", 600)]
    public void Parse_WriteRateLimit_IsRead(string value, int expected)
    {
        Assert.AreEqual(expected, Parse(["--profile", "dev", "--write-rate-limit", value]).WriteRateLimit);
        Assert.AreEqual(expected, Parse([], new Dictionary<string, string> { ["DVT_MCP_PROFILE"] = "dev", ["DVT_MCP_WRITE_RATE_LIMIT"] = value }).WriteRateLimit);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("601")]
    public void Parse_InvalidWriteRateLimit_Throws(string value) =>
        Assert.AreEqual("mcp.settings.invalidValue", ErrorOf(["--profile", "dev", "--write-rate-limit=" + value]));

    [TestMethod]
    public void Settings_Defaults_ValidateQueriesAndCacheInMemory()
    {
        var settings = new McpSettings { ProfileName = "dev" };

        Assert.IsTrue(settings.ValidateQueries);
        Assert.AreEqual((McpSettings.DefaultMetadataTtl, false, (string?)null), (settings.MetadataTtl, settings.MetadataDiskCache, settings.MetadataSnapshot));
    }

    [TestMethod]
    public void Parse_MetadataOptions_AreRead()
    {
        var settings = Parse(["--profile", "dev", "--metadata-snapshot", " metadata/snapshot ", "--metadata-ttl=0", "--metadata-disk-cache", "--no-query-validation"]);
        var fromEnvironment = Parse([], new Dictionary<string, string>
        {
            ["DVT_MCP_PROFILE"] = "dev",
            ["DVT_MCP_METADATA_TTL"] = "86400",
            ["DVT_MCP_METADATA_DISK_CACHE"] = "yes",
            ["DVT_MCP_NO_QUERY_VALIDATION"] = "false",
        });

        Assert.AreEqual(("metadata/snapshot", 0, true, false), (settings.MetadataSnapshot, settings.MetadataTtl, settings.MetadataDiskCache, settings.ValidateQueries));
        Assert.AreEqual((86400, true, true), (fromEnvironment.MetadataTtl, fromEnvironment.MetadataDiskCache, fromEnvironment.ValidateQueries));
    }

    [TestMethod]
    [DataRow("--metadata-ttl", "86401")]
    [DataRow("--metadata-ttl", "-1")]
    [DataRow("--metadata-snapshot", " ")]
    public void Parse_InvalidMetadataOptions_Throw(string option, string value) =>
        Assert.AreEqual("mcp.settings.invalidValue", ErrorOf(["--profile", "dev", option + "=" + value]));

    [TestMethod]
    public void Parse_AllOptions_AreRead()
    {
        var settings = Parse(
        [
            "--profile=test", "--toolsets", "data, Metadata,dev", "--allow-write", "--allow-production-write=yes",
            "--row-limit", "5000", "--response-budget=1000", "--allow-tables", "account,contact",
            "--deny-tables", "contact", "--deny-columns", "account.revenue", "--no-default-deny",
        ]);

        Assert.AreEqual("test", settings.ProfileName);
        CollectionAssert.AreEquivalent(new[] { Toolset.Data, Toolset.Metadata, Toolset.Dev }, settings.Toolsets.ToArray());
        Assert.IsTrue(settings.AllowWrite);
        Assert.IsTrue(settings.AllowProductionWrite);
        Assert.AreEqual(5000, settings.RowLimit);
        Assert.AreEqual(1000, settings.ResponseBudget);
        Assert.IsTrue(settings.Access.IsTableAllowed("account"));
        Assert.IsFalse(settings.Access.IsTableAllowed("contact"));
        Assert.IsFalse(settings.Access.IsTableAllowed("lead"));
        Assert.IsTrue(settings.Access.IsColumnDenied("account", "revenue"));
        Assert.IsFalse(settings.Access.IsColumnDenied("account", "adx_password"));
        Assert.IsFalse(settings.Access.IsTableAllowed("annotation"));
    }

    [TestMethod]
    public void Parse_NoDefaultDeny_KeepsExplicitDenials()
    {
        var settings = Parse(["--profile", "dev", "--no-default-deny", "--deny-tables", "email"]);

        Assert.IsTrue(settings.Access.IsTableAllowed("annotation"));
        Assert.IsFalse(settings.Access.IsTableAllowed("email"));
        Assert.IsFalse(settings.Access.IsColumnDenied("systemuser", "secretcolumn"));
    }

    [TestMethod]
    public void Parse_DefaultDenyKept_AddsExplicitDenials()
    {
        var settings = Parse(["--profile", "dev", "--deny-tables", "lead", "--deny-columns", "*ssn*"]);

        Assert.IsFalse(settings.Access.IsTableAllowed("lead"));
        Assert.IsFalse(settings.Access.IsTableAllowed("email"));
        Assert.IsTrue(settings.Access.IsColumnDenied("contact", "x_ssn"));
        Assert.IsTrue(settings.Access.IsColumnDenied("contact", "x_secretvalue"));
    }

    [TestMethod]
    public void Parse_Environment_IsReadAndArgumentsWin()
    {
        var environment = new Dictionary<string, string>
        {
            ["DVT_MCP_PROFILE"] = "from-env",
            ["DVT_MCP_ROW_LIMIT"] = "10",
            ["DVT_MCP_ALLOW_WRITE"] = "1",
            ["DVT_MCP_TOOLSETS"] = "metadata",
        };

        var fromEnvironment = Parse([], environment);
        var overridden = Parse(["--profile", "from-args", "--allow-write=false", "--row-limit", "20"], environment);

        Assert.AreEqual("from-env", fromEnvironment.ProfileName);
        Assert.AreEqual(10, fromEnvironment.RowLimit);
        Assert.IsTrue(fromEnvironment.AllowWrite);
        CollectionAssert.AreEquivalent(new[] { Toolset.Metadata }, fromEnvironment.Toolsets.ToArray());
        Assert.AreEqual("from-args", overridden.ProfileName);
        Assert.AreEqual(20, overridden.RowLimit);
        Assert.IsFalse(overridden.AllowWrite);
    }

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("TRUE", true)]
    [DataRow(" yes ", true)]
    [DataRow("1", true)]
    [DataRow("false", false)]
    [DataRow("no", false)]
    [DataRow("0", false)]
    public void Parse_FlagValues_AreRecognized(string text, bool expected)
    {
        Assert.AreEqual(expected, Parse(["--profile", "dev", "--allow-write=" + text]).AllowWrite);
    }

    [TestMethod]
    public void Parse_InvalidFlag_Throws()
    {
        Assert.AreEqual("mcp.settings.invalidValue", ErrorOf(["--profile", "dev", "--allow-write=maybe"]));
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("5001")]
    [DataRow("-1")]
    [DataRow("ten")]
    [DataRow("+5")]
    public void Parse_InvalidRowLimit_Throws(string value)
    {
        Assert.AreEqual("mcp.settings.invalidValue", ErrorOf(["--profile", "dev", "--row-limit", value]));
    }

    [TestMethod]
    [DataRow("1", 1)]
    [DataRow("5000", 5000)]
    public void Parse_RowLimitBounds_AreAccepted(string value, int expected)
    {
        Assert.AreEqual(expected, Parse(["--profile", "dev", "--row-limit", value]).RowLimit);
    }

    [TestMethod]
    [DataRow("999", false)]
    [DataRow("1000", true)]
    [DataRow("1000000", true)]
    [DataRow("1000001", false)]
    public void Parse_ResponseBudgetBounds(string value, bool valid)
    {
        if (valid)
        {
            Assert.AreEqual(int.Parse(value, System.Globalization.CultureInfo.InvariantCulture), Parse(["--profile", "dev", "--response-budget", value]).ResponseBudget);
        }
        else
        {
            Assert.AreEqual("mcp.settings.invalidValue", ErrorOf(["--profile", "dev", "--response-budget", value]));
        }
    }

    [TestMethod]
    public void Parse_UnknownToolset_Throws()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => Parse(["--profile", "dev", "--toolsets", "data,1"]));

        Assert.AreEqual("mcp.settings.invalidValue", exception.ErrorCode);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("value", out var value));
        Assert.AreEqual("1", value);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("option", out var option));
        Assert.AreEqual("--toolsets", option);
    }

    [TestMethod]
    [DataRow("--unknown")]
    [DataRow("profile")]
    [DataRow("-p")]
    [DataRow("--")]
    [DataRow("xxprofile")]
    [DataRow("--=dev")]
    public void Parse_UnknownOption_Throws(string argument)
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => Parse([argument, "x", "--profile", "dev"]));

        Assert.AreEqual("mcp.settings.unknownOption", exception.ErrorCode);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("option", out var option));
        Assert.AreEqual(argument, option);
    }

    [TestMethod]
    public void Parse_ValueMissingAtEnd_Throws()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => Parse(["--profile"]));

        Assert.AreEqual("mcp.settings.valueMissing", exception.ErrorCode);
        Assert.IsTrue(exception.Error.Arguments.TryGetValue("option", out var option));
        Assert.AreEqual("--profile", option);
    }

    [TestMethod]
    public void Parse_ValueMissingBeforeNextOption_Throws()
    {
        Assert.AreEqual("mcp.settings.valueMissing", ErrorOf(["--profile", "--allow-write"]));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    public void Parse_BlankProfile_Throws(string profile)
    {
        Assert.AreEqual("mcp.settings.profileMissing", ErrorOf(["--profile=" + profile]));
    }

    [TestMethod]
    public void Parse_ProfileIsTrimmed()
    {
        Assert.AreEqual("dev", Parse(["--profile", " dev "]).ProfileName);
    }

    [TestMethod]
    public void Parse_NoProfile_Throws()
    {
        Assert.AreEqual("mcp.settings.profileMissing", ErrorOf([]));
    }

    [TestMethod]
    public void VariableOf_MapsOptionNames()
    {
        Assert.AreEqual("DVT_MCP_ALLOW_PRODUCTION_WRITE", SettingsParser.VariableOf("allow-production-write"));
        Assert.ThrowsExactly<ArgumentNullException>(() => SettingsParser.VariableOf(null!));
    }

    [TestMethod]
    public void Parse_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SettingsParser.Parse(null!, new ProcessEnvironmentVariables(_ => null)));
        Assert.ThrowsExactly<ArgumentNullException>(() => SettingsParser.Parse([], null!));
    }
}

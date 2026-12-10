// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Http.Configuration;
using D365Tools.Mcp.Http.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Mcp.Http.Tests.Configuration;

[TestClass]
public sealed class HttpSettingsParserTests
{
    private static readonly McpSettings ReadOnly = new() { ProfileName = "hosted" };

    private static HttpSettings Parse(Dictionary<string, string?> variables, McpSettings? mcp = null) =>
        HttpSettingsParser.Parse(TestApp.Environment(variables), mcp ?? ReadOnly);

    private static object? Arg(D365Error error, string name) => error.Arguments.TryGetValue(name, out var value) ? value : null;

    private static D365Error Fails(Dictionary<string, string?> variables, McpSettings? mcp = null) =>
        Assert.ThrowsExactly<D365Exception>(() => Parse(variables, mcp)).Error;

    [TestMethod]
    public void Parse_UsesSafeDefaults()
    {
        var settings = Parse(TestApp.Variables());

        Assert.AreEqual(TestTokens.Tenant, settings.TenantId);
        CollectionAssert.AreEqual(new[] { TestTokens.Audience }, (System.Collections.ICollection)settings.Audiences);
        Assert.AreEqual(new Uri("https://login.microsoftonline.com/"), settings.AuthorityHost);
        Assert.AreEqual(new Uri(TestTokens.Issuer), settings.Authority);
        Assert.AreEqual(TestTokens.Role, settings.RequiredRole);
        Assert.AreEqual(TestTokens.Scope, settings.RequiredScope);
        Assert.IsNull(settings.WriteRole);
        Assert.AreEqual(120, settings.RateLimit);
        Assert.AreEqual(1_048_576, settings.MaxRequestBodyBytes);
        Assert.AreEqual(8080, settings.Port);
        Assert.IsNull(settings.Resource);
        Assert.AreEqual(new Uri("https://example.invalid/"), settings.DataverseUrl);
        Assert.AreEqual(EnvironmentType.Dev, settings.EnvironmentType);
        Assert.AreEqual(AuthenticationKind.ManagedIdentity, settings.Authentication.Kind);
        Assert.AreEqual(TestTokens.Tenant, settings.Authentication.TenantId);
        Assert.IsNull(settings.Authentication.ClientId);
        Assert.IsNull(settings.Authentication.SecretReference);
    }

    [TestMethod]
    public void Parse_ReadsEveryValue()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.Audience] = " api://one , two ,";
        variables[HttpSettingsParser.AuthorityHost] = "https://login.microsoftonline.us/";
        variables[HttpSettingsParser.RequiredRole] = " Role.A ";
        variables[HttpSettingsParser.RequiredScope] = " scope.a ";
        variables[HttpSettingsParser.WriteRole] = " Role.W ";
        variables[HttpSettingsParser.RateLimit] = "10000";
        variables[HttpSettingsParser.MaxRequestBytes] = "16777216";
        variables[HttpSettingsParser.Port] = "65535";
        variables[HttpSettingsParser.Resource] = "https://mcp.example.invalid/mcp";
        variables[HttpSettingsParser.EnvironmentType] = " prod ";
        variables[HttpSettingsParser.Authentication] = "clientsecret";
        variables[HttpSettingsParser.ClientId] = "app-id";
        variables[HttpSettingsParser.AzureClientId] = "identity-id";
        variables[HttpSettingsParser.SecretReference] = "env:DVT_DATAVERSE_SECRET";

        var settings = Parse(variables, ReadOnly with { AllowWrite = true });

        CollectionAssert.AreEqual(new[] { "api://one", "two" }, (System.Collections.ICollection)settings.Audiences);
        Assert.AreEqual(new Uri("https://login.microsoftonline.us/" + TestTokens.Tenant + "/v2.0"), settings.Authority);
        Assert.AreEqual("Role.A", settings.RequiredRole);
        Assert.AreEqual("scope.a", settings.RequiredScope);
        Assert.AreEqual("Role.W", settings.WriteRole);
        Assert.AreEqual(10_000, settings.RateLimit);
        Assert.AreEqual(16_777_216, settings.MaxRequestBodyBytes);
        Assert.AreEqual(65_535, settings.Port);
        Assert.AreEqual(new Uri("https://mcp.example.invalid/mcp"), settings.Resource);
        Assert.AreEqual(EnvironmentType.Prod, settings.EnvironmentType);
        Assert.AreEqual(AuthenticationKind.ClientSecret, settings.Authentication.Kind);
        Assert.AreEqual("app-id", settings.Authentication.ClientId);
        Assert.AreEqual("env:DVT_DATAVERSE_SECRET", settings.Authentication.SecretReference);
    }

    [TestMethod]
    public void Parse_TakesTheManagedIdentityClientIdFromAzureClientId()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.AzureClientId] = "identity-id";
        variables[HttpSettingsParser.Authentication] = "FederatedCredential";

        var settings = Parse(variables);

        Assert.AreEqual("identity-id", settings.Authentication.ClientId);
        Assert.AreEqual(AuthenticationKind.FederatedCredential, settings.Authentication.Kind);
    }

    [TestMethod]
    [DataRow(HttpSettingsParser.TenantId)]
    [DataRow(HttpSettingsParser.Audience)]
    [DataRow(HttpSettingsParser.DataverseUrl)]
    [DataRow(HttpSettingsParser.EnvironmentType)]
    public void Parse_RequiresTheSetting(string variable)
    {
        var variables = TestApp.Variables();
        variables.Remove(variable);

        var error = Fails(variables);

        Assert.AreEqual(McpErrorKeys.HttpSettingMissing, error.Key);
        Assert.AreEqual(variable, Arg(error, "variable"));
    }

    [TestMethod]
    [DataRow(HttpSettingsParser.TenantId, "  ")]
    [DataRow(HttpSettingsParser.Audience, " , ")]
    public void Parse_RejectsBlankRequiredSettings(string variable, string value)
    {
        var variables = TestApp.Variables();
        variables[variable] = value;

        Assert.AreEqual(McpErrorKeys.HttpSettingMissing, Fails(variables).Key);
    }

    [TestMethod]
    [DataRow(HttpSettingsParser.DataverseUrl, "http://example.invalid/")]
    [DataRow(HttpSettingsParser.DataverseUrl, "example.invalid")]
    [DataRow(HttpSettingsParser.AuthorityHost, "http://login.example.invalid/")]
    [DataRow(HttpSettingsParser.Resource, "ftp://mcp.example.invalid/")]
    [DataRow(HttpSettingsParser.EnvironmentType, "staging")]
    [DataRow(HttpSettingsParser.Authentication, "DeviceCode")]
    [DataRow(HttpSettingsParser.Authentication, "Certificate")]
    [DataRow(HttpSettingsParser.RateLimit, "0")]
    [DataRow(HttpSettingsParser.RateLimit, "10001")]
    [DataRow(HttpSettingsParser.RateLimit, "-1")]
    [DataRow(HttpSettingsParser.RateLimit, "ten")]
    [DataRow(HttpSettingsParser.MaxRequestBytes, "1023")]
    [DataRow(HttpSettingsParser.MaxRequestBytes, "16777217")]
    [DataRow(HttpSettingsParser.Port, "0")]
    [DataRow(HttpSettingsParser.Port, "65536")]
    public void Parse_RejectsInvalidValues(string variable, string value)
    {
        var variables = TestApp.Variables();
        variables[variable] = value;

        var error = Fails(variables);

        Assert.AreEqual(McpErrorKeys.HttpSettingInvalid, error.Key);
        Assert.AreEqual(variable, Arg(error, "variable"));
        Assert.AreEqual(value, Arg(error, "value"));
    }

    [TestMethod]
    public void Parse_AcceptsTheLowestValues()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.RateLimit] = "1";
        variables[HttpSettingsParser.MaxRequestBytes] = "1024";
        variables[HttpSettingsParser.Port] = "1";

        var settings = Parse(variables);

        Assert.AreEqual(1, settings.RateLimit);
        Assert.AreEqual(1024, settings.MaxRequestBodyBytes);
        Assert.AreEqual(1, settings.Port);
    }

    [TestMethod]
    public void Parse_TreatsBlankOptionalValuesAsUnset()
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.RequiredScope] = "  ";
        variables[HttpSettingsParser.WriteRole] = "  ";

        var settings = Parse(variables);

        Assert.IsNull(settings.RequiredScope);
        Assert.IsNull(settings.WriteRole);
    }

    [TestMethod]
    [DataRow(null, null)]
    [DataRow(" ", "")]
    public void Parse_RequiresARoleOrScope(string? role, string? scope)
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.RequiredRole] = role;
        variables[HttpSettingsParser.RequiredScope] = scope;

        var error = Fails(variables);

        Assert.AreEqual(McpErrorKeys.HttpPermissionMissing, error.Key);
        Assert.AreEqual(HttpSettingsParser.RequiredRole, Arg(error, "role"));
        Assert.AreEqual(HttpSettingsParser.RequiredScope, Arg(error, "scope"));
    }

    [TestMethod]
    [DataRow(HttpSettingsParser.RequiredRole)]
    [DataRow(HttpSettingsParser.RequiredScope)]
    public void Parse_AcceptsEitherRoleOrScope(string kept)
    {
        var variables = TestApp.Variables();
        variables.Remove(kept == HttpSettingsParser.RequiredRole ? HttpSettingsParser.RequiredScope : HttpSettingsParser.RequiredRole);

        var settings = Parse(variables);

        Assert.IsTrue(settings.RequiredRole is not null || settings.RequiredScope is not null);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(" ")]
    public void Parse_RequiresAWriteRole_WhenWritesAreAllowed(string? writeRole)
    {
        var variables = TestApp.Variables();
        variables[HttpSettingsParser.WriteRole] = writeRole;

        var error = Fails(variables, ReadOnly with { AllowWrite = true });

        Assert.AreEqual(McpErrorKeys.HttpWriteRoleMissing, error.Key);
        Assert.AreEqual(HttpSettingsParser.WriteRole, Arg(error, "variable"));
    }

    [TestMethod]
    public void Parse_RejectsNullArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => HttpSettingsParser.Parse(null!, ReadOnly));
        Assert.ThrowsExactly<ArgumentNullException>(() => HttpSettingsParser.Parse(TestApp.Environment(TestApp.Variables()), null!));
    }
}

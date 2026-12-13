// SPDX-License-Identifier: AGPL-3.0-only

using System;
using D365Tools.Connection.Platform;
using D365Tools.Connection.TokenCache;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.TokenCache;

[TestClass]
public sealed class TokenCacheOptionsTests
{
    private readonly IEnvironmentVariables _environment = Substitute.For<IEnvironmentVariables>();

    [TestInitialize]
    public void HomeOnly()
    {
        _environment.Read(Arg.Any<string>()).Returns((string?)null);
        _environment.Read("HOME").Returns("/home/dev");
    }

    [TestMethod]
    public void FromEnvironment_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => TokenCacheOptions.FromEnvironment(null!, _environment));
        Assert.ThrowsExactly<ArgumentNullException>(() => TokenCacheOptions.FromEnvironment(new ConfigurationPaths(_environment), null!));
    }

    [TestMethod]
    public void FromEnvironment_VariableUnset_KeepsFallbackOffAndUsesXdgCacheDirectory()
    {
        var options = TokenCacheOptions.FromEnvironment(new ConfigurationPaths(_environment), _environment);

        Assert.IsFalse(options.AllowUnencryptedFallback);
        Assert.AreEqual("/home/dev/.cache/d365tools", options.CacheDirectory);
        Assert.AreEqual("msal-token-cache.bin", options.CacheFileName);
    }

    [TestMethod]
    [DataRow("1")]
    [DataRow("true")]
    [DataRow("TRUE")]
    [DataRow("True")]
    public void FromEnvironment_VariableEnabled_AllowsFallback(string value)
    {
        _environment.Read(TokenCacheOptions.AllowUnencryptedVariable).Returns(value);

        Assert.IsTrue(TokenCacheOptions.FromEnvironment(new ConfigurationPaths(_environment), _environment).AllowUnencryptedFallback);
    }

    [TestMethod]
    [DataRow("0")]
    [DataRow("false")]
    [DataRow("yes")]
    [DataRow("11")]
    [DataRow(" 1")]
    [DataRow("truee")]
    public void FromEnvironment_OtherValues_KeepFallbackOff(string value)
    {
        _environment.Read(TokenCacheOptions.AllowUnencryptedVariable).Returns(value);

        Assert.IsFalse(TokenCacheOptions.FromEnvironment(new ConfigurationPaths(_environment), _environment).AllowUnencryptedFallback);
    }

    [TestMethod]
    public void AllowUnencryptedVariable_HasTheDocumentedName()
    {
        Assert.AreEqual("DVT_TOKEN_CACHE_UNENCRYPTED", TokenCacheOptions.AllowUnencryptedVariable);
    }
}

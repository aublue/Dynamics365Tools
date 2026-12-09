// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Secrets;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Secrets;

[TestClass]
public sealed class SecretTests
{
    private readonly IEnvironmentVariables _environment = Substitute.For<IEnvironmentVariables>();
    private readonly IProcessRunner _processes = Substitute.For<IProcessRunner>();

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void UnsetVariablesAreNull() => _environment.Read(Arg.Any<string>()).Returns((string?)null);

    [TestMethod]
    public void Constructors_NullArguments_Throw()
    {
        Assert.AreEqual("sources", Assert.ThrowsExactly<ArgumentNullException>(() => new SecretResolver(null!)).ParamName);
        Assert.ThrowsExactly<ArgumentNullException>(() => new EnvironmentSecretSource(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new KeyringSecretSource(null!));
    }

    [TestMethod]
    public async Task Resolve_EnvReference_ReadsVariable()
    {
        _environment.Read("DVT_SECRET").Returns("s3cret");

        Assert.AreEqual("s3cret", await Resolver().ResolveAsync("ENV:DVT_SECRET", TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Resolve_KeyringReference_RunsSecretTool()
    {
        _processes.RunAsync("secret-tool", Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, "from-keyring"));

        var value = await Resolver().ResolveAsync("keyring:app-secret", TestContext.CancellationToken);

        Assert.AreEqual("from-keyring", value);
        await _processes.Received(1).RunAsync(
            "secret-tool",
            Arg.Is<IReadOnlyList<string>>(args => args.SequenceEqual(new[] { "lookup", "service", "d365tools", "account", "app-secret" })),
            TestContext.CancellationToken);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(ProcessResult.NotStarted)]
    public async Task Resolve_KeyringLookupFails_ThrowsSecretNotFound(int exitCode)
    {
        _processes.RunAsync("secret-tool", Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, "ignored"));

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Resolver().ResolveAsync("keyring:missing", TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.SecretNotFound, exception.Error.Key);
        Assert.AreEqual("keyring:missing", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Resolve_EnvVariableMissing_ThrowsSecretNotFound()
    {
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Resolver().ResolveAsync("env:MISSING", TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.SecretNotFound, exception.Error.Key);
    }

    [TestMethod]
    [DataRow("plain-secret")]
    [DataRow(":NAME")]
    [DataRow("env:")]
    [DataRow("vault:NAME")]
    public async Task Resolve_UnsupportedReference_ThrowsSourceUnsupported(string reference)
    {
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Resolver().ResolveAsync(reference, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.SecretSourceUnsupported, exception.Error.Key);
        Assert.AreEqual(reference, exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Resolve_NameWithColon_KeepsRest()
    {
        _environment.Read("A:B").Returns("value");

        Assert.AreEqual("value", await Resolver().ResolveAsync("env:A:B", TestContext.CancellationToken));
    }

    [TestMethod]
    public async Task Resolve_Null_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => Resolver().ResolveAsync(null!, TestContext.CancellationToken));
    }

    private SecretResolver Resolver() =>
        new([new EnvironmentSecretSource(_environment), new KeyringSecretSource(_processes)]);
}

// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Threading.Tasks;
using D365Tools.Cli.Tests.TestSupport;
using D365Tools.Connection;
using D365Tools.Connection.Authentication;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class CommandLineTests
{
    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string Snapshot(string name) =>
        Normalize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Snapshots", name + ".txt")));

    [TestMethod]
    [DataRow("root", new string[0])]
    [DataRow("auth", new[] { "auth" })]
    [DataRow("auth-profile", new[] { "auth", "profile" })]
    [DataRow("auth-profile-list", new[] { "auth", "profile", "list" })]
    [DataRow("auth-profile-show", new[] { "auth", "profile", "show" })]
    [DataRow("auth-profile-add", new[] { "auth", "profile", "add" })]
    [DataRow("auth-profile-remove", new[] { "auth", "profile", "remove" })]
    [DataRow("auth-login", new[] { "auth", "login" })]
    [DataRow("auth-whoami", new[] { "auth", "whoami" })]
    [DataRow("gen", new[] { "gen" })]
    [DataRow("solution", new[] { "solution" })]
    [DataRow("solution-normalize", new[] { "solution", "normalize" })]
    [DataRow("solution-version", new[] { "solution", "version" })]
    [DataRow("solution-mapping", new[] { "solution", "mapping" })]
    [DataRow("solution-normalize-zip", new[] { "solution", "normalize-zip" })]
    [DataRow("solution-ribbon", new[] { "solution", "ribbon" })]
    [DataRow("solution-view", new[] { "solution", "view" })]
    [DataRow("solution-form", new[] { "solution", "form" })]
    [DataRow("new", new[] { "new" })]
    [DataRow("new-plugin", new[] { "new", "plugin" })]
    [DataRow("new-custom-api", new[] { "new", "custom-api" })]
    [DataRow("new-form-script", new[] { "new", "form-script" })]
    [DataRow("new-i18n-key", new[] { "new", "i18n-key" })]
    [DataRow("new-pcf", new[] { "new", "pcf" })]
    [DataRow("plugin", new[] { "plugin" })]
    [DataRow("plugin-manifest", new[] { "plugin", "manifest" })]
    [DataRow("solution-export", new[] { "solution", "export" })]
    [DataRow("solution-deploy", new[] { "solution", "deploy" })]
    [DataRow("push", new[] { "push" })]
    [DataRow("push-web", new[] { "push", "web" })]
    [DataRow("push-plugin", new[] { "push", "plugin" })]
    [DataRow("env", new[] { "env" })]
    [DataRow("env-diff", new[] { "env", "diff" })]
    [DataRow("lock", new[] { "lock" })]
    [DataRow("data", new[] { "data" })]
    [DataRow("data-export", new[] { "data", "export" })]
    [DataRow("data-import", new[] { "data", "import" })]
    [DataRow("data-diff", new[] { "data", "diff" })]
    [DataRow("data-convert", new[] { "data", "convert" })]
    [DataRow("lock-status", new[] { "lock", "status" })]
    [DataRow("lock-release", new[] { "lock", "release" })]
    public async Task Help_MatchesSnapshot(string snapshot, string[] command)
    {
        using var harness = new CliHarness();
        string[] args = [.. command, "--help"];

        var exitCode = await harness.RunAsync(args);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(Snapshot(snapshot), Normalize(harness.Out.ToString()), "Update the snapshot file if the help change is intended.");
        Assert.AreEqual(string.Empty, harness.Error.ToString());
    }

    [TestMethod]
    public async Task Version_ExitsWithSuccess()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("--version");

        Assert.AreEqual(0, exitCode);
        Assert.AreNotEqual(string.Empty, harness.Out.ToString().Trim());
    }

    [TestMethod]
    public async Task NoCommand_IsUsageError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync();

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual("error cli.usage.invalid: Invalid command line: Required command was not provided.\n", Normalize(harness.Error.ToString()));
        Assert.AreEqual(string.Empty, harness.Out.ToString());
    }

    [TestMethod]
    public async Task UnknownCommand_IsUsageError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("bogus");

        Assert.AreEqual(2, exitCode);
        StringAssert.Contains(harness.Error.ToString(), "Unrecognized command or argument 'bogus'.", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task MissingArgument_IsUsageError_AndReportsEveryParseError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("auth", "profile", "add");

        Assert.AreEqual(2, exitCode);
        var lines = Normalize(harness.Error.ToString()).TrimEnd().Split('\n');
        Assert.IsGreaterThanOrEqualTo(3, lines.Length);
        foreach (var line in lines)
        {
            StringAssert.StartsWith(line, "error cli.usage.invalid: ", StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public async Task UsageError_Json_IsWrittenAsJsonToStandardError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("bogus", "--json");

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual(
            "{\"error\":{\"key\":\"cli.usage.invalid\",\"message\":\"Invalid command line: Required command was not provided.\",\"exitCode\":2}}\n"
            + "{\"error\":{\"key\":\"cli.usage.invalid\",\"message\":\"Invalid command line: Unrecognized command or argument 'bogus'.\",\"exitCode\":2}}\n",
            Normalize(harness.Error.ToString()).Replace("\\u0027", "'", StringComparison.Ordinal));
        Assert.AreEqual(string.Empty, harness.Out.ToString());
    }

    [TestMethod]
    public async Task Error_WithColor_ColorsOnlyThePrefix()
    {
        using var harness = new CliHarness { ColorAllowed = true };

        await harness.RunAsync("auth", "profile", "show", "nope");

        StringAssert.StartsWith(harness.Error.ToString(), "\u001b[31merror\u001b[0m connection.profile.notFound: ", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Error_WithNoColorOption_HasNoEscapeCodes()
    {
        using var harness = new CliHarness { ColorAllowed = true };

        await harness.RunAsync("auth", "profile", "show", "nope", "--no-color");

        StringAssert.StartsWith(harness.Error.ToString(), "error connection.profile.notFound: ", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Error_Json_ContainsKeyMessageAndExitCode()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("auth", "profile", "show", "nope", "--json");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual(
            "{\"error\":{\"key\":\"connection.profile.notFound\",\"message\":\"No connection profile named nope exists.\",\"exitCode\":1}}",
            harness.Error.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task UnexpectedException_IsRedacted_AndExitsWithFailure()
    {
        using var harness = new CliHarness();
        var store = Substitute.For<D365Tools.Connection.Profiles.IConnectionProfileStore>();
        store.ListAsync(default).ReturnsForAnyArgs<System.Collections.Generic.IReadOnlyList<D365Tools.Connection.Profiles.ConnectionProfile>>(
            _ => throw new InvalidOperationException("failed with client_secret=hunter2 and eyJhbGciOi.eyJzdWIiOiIxIn0.c2ln"));

        var exitCode = await harness.RunAsync(services => services.AddSingleton(store), "auth", "profile", "list", "--verbose");

        Assert.AreEqual(1, exitCode);
        var text = harness.Error.ToString();
        StringAssert.StartsWith(text, "error cli.unexpected: Unexpected error: System.InvalidOperationException: failed with client_secret=[redacted] and [redacted]", StringComparison.Ordinal);
        Assert.IsFalse(text.Contains("hunter2", StringComparison.Ordinal));
        Assert.IsFalse(text.Contains("eyJ", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task D365ExceptionText_IsRedacted()
    {
        using var harness = new CliHarness();
        var store = Substitute.For<D365Tools.Connection.Profiles.IConnectionProfileStore>();
        store.ListAsync(default).ReturnsForAnyArgs<System.Collections.Generic.IReadOnlyList<D365Tools.Connection.Profiles.ConnectionProfile>>(
            _ => throw new D365Exception(ConnectionErrorKeys.AuthenticationFailed, new TranslationArgument("reason", "Bearer abc.def-ghi")));

        var exitCode = await harness.RunAsync(services => services.AddSingleton(store), "auth", "profile", "list");

        Assert.AreEqual(3, exitCode);
        Assert.AreEqual("error connection.authentication.failed: Sign-in failed (Bearer [redacted]).\n", Normalize(harness.Error.ToString()));
    }

    [TestMethod]
    public async Task Verbose_ExceptionWithoutCause_PrintsNoCauseLine()
    {
        using var harness = new CliHarness();

        await harness.RunAsync("auth", "profile", "show", "nope", "--verbose");

        Assert.AreEqual(1, Normalize(harness.Error.ToString()).TrimEnd().Split('\n').Length);
    }

    [TestMethod]
    public async Task GlobalOptions_AreAcceptedBeforeAndAfterTheCommand()
    {
        using var harness = new CliHarness();

        var before = await harness.RunAsync("--json", "auth", "profile", "list");
        var after = await harness.RunAsync("auth", "profile", "list", "--json");

        Assert.AreEqual(0, before);
        Assert.AreEqual(0, after);
        Assert.AreEqual("{\"profiles\":[]}\n{\"profiles\":[]}\n", Normalize(harness.Out.ToString()));
    }

    [TestMethod]
    public void Configure_ReplacesDefaultServices()
    {
        var environment = new D365Tools.Connection.Platform.ProcessEnvironmentVariables(_ => null);
        using var services = CompositionRoot.Build(new CliStreams(TextWriter.Null, TextWriter.Null, false), environment, s => s.AddSingleton(Substitute.For<IDeviceCodePresenter>()));

        Assert.IsNotNull(services.GetService<IDeviceCodePresenter>());
    }
}

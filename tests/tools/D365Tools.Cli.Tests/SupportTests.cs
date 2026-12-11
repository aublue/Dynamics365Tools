// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Cli.Tests.TestSupport;
using D365Tools.Connection;
using D365Tools.Connection.Authentication;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Msal;
using D365Tools.Connection.Platform;
using D365Tools.Connection.Profiles;
using D365Tools.Connection.Secrets;
using D365Tools.Connection.TokenCache;
using D365Tools.Runtime.Errors;
using D365Tools.Runtime.I18n;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class SupportTests
{
    private const string Jwt = "eyJhbGciOi.eyJzdWIiOiIxIn0.c2lnbmF0dXJl";

    [TestMethod]
    public void TextTable_AlignsColumns_AndTrimsTrailingBlanks()
    {
        using var writer = new StringWriter();

        TextTable.Write(writer, ["A", "BB"], [["long", "x"], ["s", ""]]);

        Assert.AreEqual("A     BB\nlong  x\ns\n", writer.ToString().Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [TestMethod]
    public void TextTable_EmptyRows_WritesHeaderOnly()
    {
        using var writer = new StringWriter();

        TextTable.Write(writer, ["NAME", "TYPE"], []);

        Assert.AreEqual("NAME  TYPE", writer.ToString().TrimEnd());
    }

    [TestMethod]
    [DataRow(false, null, true)]
    [DataRow(true, null, false)]
    [DataRow(false, "1", false)]
    public void ForConsole_ColorNeedsTerminalAndNoNoColorVariable(bool redirected, string? noColor, bool expected)
    {
        var environment = Substitute.For<IEnvironmentVariables>();
        environment.Read("NO_COLOR").Returns(noColor);

        var streams = CliStreams.ForConsole(TextWriter.Null, TextWriter.Null, redirected, environment);

        Assert.AreEqual(expected, streams.ColorAllowed);
    }

    [TestMethod]
    [DataRow("env:NAME")]
    [DataRow("keyring:NAME")]
    [DataRow(null)]
    public void SecretReferences_Reference_IsAccepted(string? reference)
    {
        Assert.AreEqual(reference, SecretReferences.Validate(reference));
    }

    [TestMethod]
    [DataRow("env:")]
    [DataRow("keyring:")]
    [DataRow("ENV:NAME")]
    [DataRow("hunter2")]
    [DataRow("")]
    public void SecretReferences_PlainValue_IsRejected(string reference)
    {
        var error = Assert.ThrowsExactly<D365Exception>(() => SecretReferences.Validate(reference));

        Assert.AreEqual("cli.usage.secretReference", error.ErrorCode);
    }

    [TestMethod]
    public void CliJson_Name_IsCamelCase()
    {
        Assert.AreEqual("clientSecret", CliJson.Name(AuthenticationKind.ClientSecret));
        Assert.AreEqual("dev", CliJson.Name(EnvironmentType.Dev));
    }

    [TestMethod]
    public void EnglishCatalog_TextsCoverCliConnectionSolutionRegistrationAlmAndDataKeys_WithoutUnusedTexts()
    {
        var keys = typeof(CliKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Concat(typeof(ConnectionErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            .Concat(typeof(D365Tools.Solutions.SolutionErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            .Concat(typeof(D365Tools.Registration.RegistrationErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            .Concat(typeof(D365Tools.Scaffolding.ScaffoldErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            .Concat(typeof(D365Tools.Alm.AlmErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            .Concat(typeof(D365Tools.ConfigData.ConfigDataErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            .Concat(typeof(D365Tools.Solutions.Customizing.CustomizingErrorKeys).GetFields(BindingFlags.Public | BindingFlags.Static))
            .Select(field => ((TranslationKey)field.GetValue(null)!).Value)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var texts = EnglishCatalog.Entries().Select(entry => entry.Key.Value).Order(StringComparer.Ordinal).ToArray();

        CollectionAssert.AreEqual(keys, texts);
    }

    [TestMethod]
    public void EnglishCatalog_Translator_ResolvesPlaceholders()
    {
        var text = EnglishCatalog.CreateTranslator().Translate(
            ConnectionErrorKeys.ProfileNotFound,
            TranslationArguments.Create(new TranslationArgument("name", "dev")));

        Assert.AreEqual("No connection profile named dev exists.", text);
    }

    [TestMethod]
    public async Task ConsoleDeviceCodePresenter_WritesPromptToStandardError()
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var presenter = new ConsoleDeviceCodePresenter(new CliStreams(output, error, false), EnglishCatalog.CreateTranslator());

        await presenter.PresentAsync(
            new DeviceCodePrompt("ABC123", new Uri("https://example.test/device"), DateTimeOffset.UnixEpoch),
            CancellationToken.None);

        Assert.AreEqual(string.Empty, output.ToString());
        Assert.AreEqual("To sign in, open https://example.test/device and enter the code ABC123.", error.ToString().TrimEnd());
    }

    [TestMethod]
    [DataRow(LogLevel.Debug, false, false)]
    [DataRow(LogLevel.Debug, true, true)]
    [DataRow(LogLevel.Trace, true, false)]
    [DataRow(LogLevel.Information, false, false)]
    [DataRow(LogLevel.Information, true, true)]
    [DataRow(LogLevel.Warning, false, true)]
    [DataRow(LogLevel.Error, false, true)]
    [DataRow(LogLevel.None, true, false)]
    public void StderrLogger_LogsWarningsAlways_AndDebugOnlyWhenVerbose(LogLevel level, bool verbose, bool expected)
    {
        using var error = new StringWriter();
        var runtime = new CliRuntime { Settings = new OutputSettings(false, verbose, false) };
        using var provider = new StderrLoggerProvider(new CliStreams(TextWriter.Null, error, false), runtime);
        var logger = provider.CreateLogger("test");

        logger.Log(level, "message");

        Assert.AreEqual(expected, logger.IsEnabled(level));
        Assert.AreEqual(expected ? level.ToString().ToLowerInvariant() + ": message" : string.Empty, error.ToString().TrimEnd());
        Assert.IsNull(logger.BeginScope("scope"));
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 1)]
    public void VerboseOnlyLogger_ForwardsClientDiagnostics_OnlyWithVerbose(bool verbose, int forwarded)
    {
        var inner = Substitute.For<ILogger>();
        inner.IsEnabled(Arg.Any<LogLevel>()).Returns(true);
        var runtime = new CliRuntime { Settings = new OutputSettings(false, verbose, false) };
        var logger = new VerboseOnlyLogger(inner, runtime);

        logger.LogError("trace C:\\x");

        Assert.AreEqual(verbose, logger.IsEnabled(LogLevel.Error));
        var scope = Substitute.For<IDisposable>();
        inner.BeginScope("scope").Returns(scope);
        Assert.AreSame(verbose ? scope : null, logger.BeginScope("scope"));
        Assert.AreEqual(forwarded, inner.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(ILogger.Log)));
    }

    [TestMethod]
    public async Task CompositionRoot_ResolvesEveryService_AndLogsRedacted()
    {
        using var harness = new CliHarness();
        var environment = new ProcessEnvironmentVariables(name => name == "HOME" ? harness.Directory : null);
        await using var services = CompositionRoot.Build(new CliStreams(TextWriter.Null, harness.Error, false), environment);

        Assert.IsNotNull(services.GetService(typeof(IDataverseConnectionFactory)));
        Assert.IsNotNull(services.GetService(typeof(IDeviceCodePresenter)));
        var sources = services.GetServices<ISecretSource>().ToArray();
        CollectionAssert.AreEqual(new[] { "env", "keyring" }, sources.Select(source => source.Scheme).ToArray());
        Assert.IsInstanceOfType<EnvironmentSecretSource>(sources[0]);
        Assert.IsInstanceOfType<KeyringSecretSource>(sources[1]);
        Assert.IsNotNull(services.GetService(typeof(ISecretResolver)));
        Assert.IsNotNull(services.GetService(typeof(ITokenCachePersistence)));
        Assert.IsNotNull(services.GetService(typeof(IServiceClientBuilder)));
        Assert.IsInstanceOfType<WindowsServiceConnector>(services.GetService(typeof(IServiceConnector)));
        Assert.IsInstanceOfType<JsonFileConnectionProfileStore>(services.GetService(typeof(IConnectionProfileStore)));
        var tokens = (ITokenProviderFactory)services.GetService(typeof(ITokenProviderFactory))!;
        var profile = new ConnectionProfile
        {
            Name = "p",
            EnvironmentUrl = new Uri("https://x.crm4.dynamics.com"),
            EnvironmentType = EnvironmentType.Dev,
            Authentication = new AuthenticationSettings { Kind = AuthenticationKind.ManagedIdentity },
        };
        Assert.IsNotNull(await tokens.CreateAsync(profile, CancellationToken.None));

        var logger = (ILogger)services.GetService(typeof(ILogger))!;
        logger.LogWarning("token {Value}", Jwt);
        Assert.AreEqual("warning: token [redacted]", harness.Error.ToString().TrimEnd());
    }

    [TestMethod]
    [DoNotParallelize]
    public async Task Program_Main_PrintsHelp()
    {
        var previous = Console.Out;
        using var output = new StringWriter();
        try
        {
            Console.SetOut(output);

            var exitCode = await Program.Main(["--help"]);

            Assert.AreEqual(0, exitCode);
            StringAssert.Contains(output.ToString(), "auth", StringComparison.Ordinal);
        }
        finally
        {
            Console.SetOut(previous);
        }
    }
}

// SPDX-License-Identifier: AGPL-3.0-only

using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using D365Tools.Cli.Tests.TestSupport;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Cli.Tests;

[TestClass]
public sealed class ProfileCommandTests
{
    private static readonly string[] _addDev =
    [
        "auth", "profile", "add", "dev", "--url", "https://contoso-dev.crm4.dynamics.com", "--kind", "clientSecret",
        "--tenant-id", "tenant", "--client-id", "client", "--secret-reference", "env:DVT_SECRET",
    ];

    [TestMethod]
    public async Task Add_WritesProfileFile_QuietOnSuccess_WithoutSecrets()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync(_addDev);

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(string.Empty, harness.Out.ToString());
        Assert.AreEqual(string.Empty, harness.Error.ToString());
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(harness.ProfileFile));
        var profile = document.RootElement.GetProperty("profiles")[0];
        Assert.AreEqual("dev", profile.GetProperty("name").GetString());
        Assert.AreEqual("dev", profile.GetProperty("environmentType").GetString());
        Assert.AreEqual("env:DVT_SECRET", profile.GetProperty("authentication").GetProperty("secretReference").GetString());
    }

    [TestMethod]
    public async Task Add_AllSettings_AreStored()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync(
            "auth", "profile", "add", "ci", "--url", "https://b.crm4.dynamics.com", "--type", "prod", "--kind", "certificate",
            "--tenant-id", "t", "--client-id", "c", "--certificate-thumbprint", "AB12", "--certificate-path", "/c.pfx",
            "--username", "u", "--secret-reference", "keyring:pfx", "--token-file", "/t", "--json");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "{\"profile\":{\"name\":\"ci\",\"environmentUrl\":\"https://b.crm4.dynamics.com/\",\"environmentType\":\"prod\","
            + "\"authentication\":{\"kind\":\"certificate\",\"tenantId\":\"t\",\"clientId\":\"c\",\"certificateThumbprint\":\"AB12\","
            + "\"certificatePath\":\"/c.pfx\",\"username\":\"u\",\"secretReference\":\"keyring:pfx\",\"tokenFilePath\":\"/t\"}}}",
            harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Add_ExistingProfile_FailsUnlessForced()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(_addDev);

        var exitCode = await harness.RunAsync(_addDev);
        var forced = await harness.RunAsync([.. _addDev, "--force"]);

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("error cli.profile.exists: The profile dev already exists; use --force to replace it.\n", harness.Error.ToString().Replace("\r\n", "\n", System.StringComparison.Ordinal));
        Assert.AreEqual(0, forced);
    }

    [TestMethod]
    public async Task Add_ExistingProfileWithOtherCasing_Fails()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(_addDev);

        var exitCode = await harness.RunAsync("auth", "profile", "add", "DEV", "--url", "https://x.crm4.dynamics.com", "--kind", "deviceCode");

        Assert.AreEqual(1, exitCode);
    }

    [TestMethod]
    public async Task Add_PlainSecret_IsRejectedAndNeverWritten()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync(
            "auth", "profile", "add", "dev", "--url", "https://x.crm4.dynamics.com", "--kind", "clientSecret", "--secret-reference", "hunter2");

        Assert.AreEqual(2, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error cli.usage.secretReference: ", System.StringComparison.Ordinal);
        Assert.IsFalse(harness.Error.ToString().Contains("hunter2", System.StringComparison.Ordinal));
        Assert.IsFalse(File.Exists(harness.ProfileFile));
    }

    [TestMethod]
    public async Task Add_InsecureUrl_IsRejectedByTheStore()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("auth", "profile", "add", "dev", "--url", "http://x.crm4.dynamics.com", "--kind", "deviceCode");

        Assert.AreEqual(1, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error connection.profile.invalid: ", System.StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("--type", "staging")]
    [DataRow("--kind", "password")]
    public async Task Add_InvalidOptionValue_IsUsageError(string option, string value)
    {
        using var harness = new CliHarness();
        string[] args = ["auth", "profile", "add", "dev", "--url", "https://x.crm4.dynamics.com", "--kind", "deviceCode", option, value];

        var exitCode = await harness.RunAsync(args);

        Assert.AreEqual(2, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error cli.usage.invalid: Invalid command line: ", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Add_RelativeUrl_IsUsageError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("auth", "profile", "add", "dev", "--url", "not a url", "--kind", "deviceCode");

        Assert.AreEqual(2, exitCode);
        Assert.AreEqual(
            "error cli.usage.invalid: Invalid command line: The environment URL must be an absolute URL.\n",
            harness.Error.ToString().Replace("\r\n", "\n", System.StringComparison.Ordinal));
        Assert.IsFalse(File.Exists(harness.ProfileFile));
    }

    [TestMethod]
    public async Task List_NoProfiles_PrintsHeaderOnly()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("auth", "profile", "list");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("NAME  TYPE  KIND  URL", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task List_PrintsTable()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(_addDev);
        await harness.RunAsync("auth", "profile", "add", "p", "--url", "https://b.crm4.dynamics.com", "--type", "build", "--kind", "managedIdentity");

        var exitCode = await harness.RunAsync("auth", "profile", "list");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "NAME  TYPE   KIND             URL\n"
            + "dev   dev    clientSecret     https://contoso-dev.crm4.dynamics.com/\n"
            + "p     build  managedIdentity  https://b.crm4.dynamics.com/\n",
            harness.Out.ToString().Replace("\r\n", "\n", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task List_Json_HasStableSchema()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(_addDev);

        var exitCode = await harness.RunAsync("auth", "profile", "list", "--json");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "{\"profiles\":[{\"name\":\"dev\",\"environmentUrl\":\"https://contoso-dev.crm4.dynamics.com/\",\"environmentType\":\"dev\","
            + "\"authentication\":{\"kind\":\"clientSecret\",\"tenantId\":\"tenant\",\"clientId\":\"client\",\"secretReference\":\"env:DVT_SECRET\"}}]}",
            harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Show_PrintsOnlyConfiguredSettings()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(_addDev);

        var exitCode = await harness.RunAsync("auth", "profile", "show", "dev");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual(
            "name:                   dev\n"
            + "url:                    https://contoso-dev.crm4.dynamics.com/\n"
            + "type:                   dev\n"
            + "kind:                   clientSecret\n"
            + "tenant-id:              tenant\n"
            + "client-id:              client\n"
            + "secret-reference:       env:DVT_SECRET\n",
            harness.Out.ToString().Replace("\r\n", "\n", System.StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task Show_AllSettings_PrintsEveryLine()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(
            "auth", "profile", "add", "ci", "--url", "https://b.crm4.dynamics.com", "--kind", "certificate", "--certificate-thumbprint", "AB",
            "--certificate-path", "/c.pfx", "--username", "u", "--token-file", "/t");

        await harness.RunAsync("auth", "profile", "show", "ci");

        var text = harness.Out.ToString();
        foreach (var label in new[] { "certificate-thumbprint:", "certificate-path:", "username:", "token-file:" })
        {
            StringAssert.Contains(text, label, System.StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public async Task Show_Json_ContainsProfile()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(_addDev);

        await harness.RunAsync("auth", "profile", "show", "dev", "--json");

        StringAssert.StartsWith(harness.Out.ToString(), "{\"profile\":{\"name\":\"dev\"", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Show_UnknownProfile_IsOperationalError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("auth", "profile", "show", "nope");

        Assert.AreEqual(1, exitCode);
        Assert.AreEqual("error connection.profile.notFound: No connection profile named nope exists.\n", harness.Error.ToString().Replace("\r\n", "\n", System.StringComparison.Ordinal));
        Assert.AreEqual(string.Empty, harness.Out.ToString());
    }

    [TestMethod]
    public async Task Remove_DeletesProfile_QuietOnSuccess()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(_addDev);

        var exitCode = await harness.RunAsync("auth", "profile", "remove", "dev");
        await harness.RunAsync("auth", "profile", "list", "--json");

        Assert.AreEqual(0, exitCode);
        Assert.AreEqual("{\"profiles\":[]}", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Remove_Json_ReportsRemovedName()
    {
        using var harness = new CliHarness();
        await harness.RunAsync(_addDev);

        await harness.RunAsync("auth", "profile", "remove", "dev", "--json");

        Assert.AreEqual("{\"removed\":\"dev\"}", harness.Out.ToString().TrimEnd());
    }

    [TestMethod]
    public async Task Remove_UnknownProfile_IsOperationalError()
    {
        using var harness = new CliHarness();

        var exitCode = await harness.RunAsync("auth", "profile", "remove", "nope");

        Assert.AreEqual(1, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error connection.profile.notFound: ", System.StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task InvalidProfileFile_IsReportedWithKey()
    {
        using var harness = new CliHarness();
        Directory.CreateDirectory(Path.GetDirectoryName(harness.ProfileFile)!);
        await File.WriteAllTextAsync(harness.ProfileFile, "{ \"profiles\": [ { \"name\": \"x\", \"clientSecret\": \"s\" } ] }");

        var exitCode = await harness.RunAsync("auth", "profile", "list");

        Assert.AreEqual(1, exitCode);
        StringAssert.StartsWith(harness.Error.ToString(), "error connection.profile.fileInvalid: ", System.StringComparison.Ordinal);
    }
}

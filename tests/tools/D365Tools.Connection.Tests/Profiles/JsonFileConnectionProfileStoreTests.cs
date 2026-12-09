// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Connection.Profiles;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Connection.Tests.Profiles;

[TestClass]
public sealed class JsonFileConnectionProfileStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "d365tools-tests-" + Guid.NewGuid().ToString("N"));

    public TestContext TestContext { get; set; } = null!;

    private string FilePath => Path.Combine(_directory, "config", "profiles.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [TestMethod]
    public void Constructor_EmptyPath_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new JsonFileConnectionProfileStore(string.Empty));
    }

    [TestMethod]
    public async Task List_NoFile_ReturnsEmpty()
    {
        var profiles = await Store().ListAsync(TestContext.CancellationToken);

        Assert.IsEmpty(profiles);
    }

    [TestMethod]
    public async Task Save_ThenGet_RoundTripsAllSettings()
    {
        var profile = Profile("dev") with
        {
            Authentication = new AuthenticationSettings
            {
                Kind = AuthenticationKind.Certificate,
                TenantId = "tenant",
                ClientId = "client",
                CertificateThumbprint = "ABCDEF",
                CertificatePath = "/certs/app.pfx",
                Username = "user@contoso.example",
                SecretReference = "env:CERT_PASSWORD",
                TokenFilePath = "/tokens/oidc",
            },
        };

        await Store().SaveAsync(profile, TestContext.CancellationToken);
        var loaded = await Store().GetAsync("DEV", TestContext.CancellationToken);

        Assert.AreEqual(profile, loaded);
    }

    [TestMethod]
    public async Task Save_WritesReadableCamelCaseJsonWithoutNulls()
    {
        await Store().SaveAsync(Profile("dev"), TestContext.CancellationToken);

        var json = await File.ReadAllTextAsync(FilePath, TestContext.CancellationToken);

        Assert.Contains("\"environmentType\": \"dev\"", json);
        Assert.Contains("\"kind\": \"interactiveBrowser\"", json);
        Assert.DoesNotContain("null", json);
        Assert.DoesNotContain("tenantId", json);
        Assert.IsFalse(File.Exists(FilePath + ".tmp"));
    }

    [TestMethod]
    public async Task Save_StaleTemporaryFile_IsReplacedAndMoved()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath + ".tmp", "stale", TestContext.CancellationToken);

        await Store().SaveAsync(Profile("dev"), TestContext.CancellationToken);

        Assert.IsFalse(File.Exists(FilePath + ".tmp"));
        Assert.AreEqual("dev", (await Store().GetAsync("dev", TestContext.CancellationToken)).Name);
    }

    [TestMethod]
    public async Task Save_CreatesOwnerOnlyFile()
    {
        await Store().SaveAsync(Profile("dev"), TestContext.CancellationToken);

        Assert.AreEqual(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FilePath));
    }

    [TestMethod]
    public async Task Save_SameNameDifferentCase_ReplacesProfile()
    {
        await Store().SaveAsync(Profile("dev"), TestContext.CancellationToken);
        await Store().SaveAsync(Profile("other"), TestContext.CancellationToken);

        await Store().SaveAsync(Profile("DEV") with { EnvironmentType = EnvironmentType.Test }, TestContext.CancellationToken);

        var profiles = await Store().ListAsync(TestContext.CancellationToken);
        Assert.HasCount(2, profiles);
        Assert.AreEqual(EnvironmentType.Test, (await Store().GetAsync("dev", TestContext.CancellationToken)).EnvironmentType);
    }

    [TestMethod]
    public async Task List_IsOrderedByNameIgnoringCase()
    {
        await Store().SaveAsync(Profile("charlie"), TestContext.CancellationToken);
        await Store().SaveAsync(Profile("Alpha"), TestContext.CancellationToken);
        await Store().SaveAsync(Profile("bravo"), TestContext.CancellationToken);

        var names = (await Store().ListAsync(TestContext.CancellationToken)).Select(profile => profile.Name).ToArray();

        CollectionAssert.AreEqual(new[] { "Alpha", "bravo", "charlie" }, names);
    }

    [TestMethod]
    public async Task Get_Unknown_ThrowsProfileNotFound()
    {
        await Store().SaveAsync(Profile("dev"), TestContext.CancellationToken);

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Store().GetAsync("prod", TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.ProfileNotFound, exception.Error.Key);
        Assert.AreEqual("prod", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public async Task Delete_Existing_RemovesAndReturnsTrue()
    {
        await Store().SaveAsync(Profile("dev"), TestContext.CancellationToken);
        await Store().SaveAsync(Profile("test"), TestContext.CancellationToken);

        Assert.IsTrue(await Store().DeleteAsync("DEV", TestContext.CancellationToken));

        var names = (await Store().ListAsync(TestContext.CancellationToken)).Select(profile => profile.Name).ToArray();
        CollectionAssert.AreEqual(new[] { "test" }, names);
    }

    [TestMethod]
    public async Task Delete_Unknown_ReturnsFalseAndDoesNotCreateFile()
    {
        Assert.IsFalse(await Store().DeleteAsync("dev", TestContext.CancellationToken));
        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    public async Task Read_FileWithSecretProperty_IsRejected()
    {
        await WriteFileAsync("""
            {"profiles":[{"name":"dev","environmentUrl":"https://contoso.crm.dynamics.com/","environmentType":"dev",
              "authentication":{"kind":"clientSecret","clientSecret":"do-not-store"}}]}
            """);

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Store().ListAsync(TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.ProfileFileInvalid, exception.Error.Key);
        Assert.AreEqual(FilePath, exception.Error.Arguments.Single().Value);
        Assert.IsInstanceOfType<System.Text.Json.JsonException>(exception.InnerException);
    }

    [TestMethod]
    [DataRow("not json")]
    [DataRow("""{"profiles":[{"name":"dev","environmentUrl":"https://x.crm.dynamics.com/","environmentType":"dev"}]}""")]
    [DataRow("""{"profiles":[{"name":"dev","environmentUrl":"https://x.crm.dynamics.com/","environmentType":3,"authentication":{"kind":"deviceCode"}}]}""")]
    [DataRow("""{"profiles":null}""")]
    [DataRow("null")]
    public async Task Read_InvalidFile_ThrowsProfileFileInvalid(string content)
    {
        await WriteFileAsync(content);

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Store().GetAsync("dev", TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.ProfileFileInvalid, exception.Error.Key);
    }

    [TestMethod]
    public async Task Read_UnreadableFile_ThrowsProfileFileInvalid()
    {
        await WriteFileAsync("{}");
        File.SetUnixFileMode(FilePath, UnixFileMode.None);
        if (Environment.UserName == "root")
        {
            Assert.Inconclusive("root can read any file.");
        }

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Store().ListAsync(TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.ProfileFileInvalid, exception.Error.Key);
        Assert.IsInstanceOfType<UnauthorizedAccessException>(exception.InnerException);
    }

    [TestMethod]
    public async Task Save_InvalidProfile_ThrowsAndWritesNothing()
    {
        var profile = Profile("dev") with { EnvironmentUrl = new Uri("http://contoso.crm.dynamics.com/") };

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Store().SaveAsync(profile, TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.ProfileInvalid, exception.Error.Key);
        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    public async Task Save_BlankName_ThrowsProfileInvalid()
    {
        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Store().SaveAsync(Profile(" "), TestContext.CancellationToken));

        Assert.AreEqual(ConnectionErrorKeys.ProfileInvalid, exception.Error.Key);
        Assert.AreEqual("Name", exception.Error.Arguments.Single(argument => argument.Name == "setting").Value);
    }

    [TestMethod]
    public async Task Save_RelativeUrl_ThrowsProfileInvalid()
    {
        var profile = Profile("dev") with { EnvironmentUrl = new Uri("contoso.crm.dynamics.com", UriKind.Relative) };

        var exception = await Assert.ThrowsExactlyAsync<D365Exception>(() => Store().SaveAsync(profile, TestContext.CancellationToken));

        Assert.AreEqual("EnvironmentUrl", exception.Error.Arguments.Single(argument => argument.Name == "setting").Value);
        Assert.AreEqual("dev", exception.Error.Arguments.Single(argument => argument.Name == "name").Value);
    }

    [TestMethod]
    public async Task Save_Null_Throws()
    {
        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => Store().SaveAsync(null!, TestContext.CancellationToken));
    }

    internal static ConnectionProfile Profile(string name) =>
        new()
        {
            Name = name,
            EnvironmentUrl = new Uri("https://contoso.crm.dynamics.com/"),
            EnvironmentType = EnvironmentType.Dev,
            Authentication = new AuthenticationSettings { Kind = AuthenticationKind.InteractiveBrowser, ClientId = "client" },
        };

    private JsonFileConnectionProfileStore Store() => new(FilePath);

    private async Task WriteFileAsync(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        await File.WriteAllTextAsync(FilePath, content, TestContext.CancellationToken);
    }
}

// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Linq;
using System.Threading.Tasks;
using D365Tools.Connection.Platform;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSubstitute;

namespace D365Tools.Connection.Tests.Platform;

[TestClass]
public sealed class PlatformTests
{
    private readonly IEnvironmentVariables _environment = Substitute.For<IEnvironmentVariables>();

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void UnsetVariablesAreNull() => _environment.Read(Arg.Any<string>()).Returns((string?)null);

    [TestMethod]
    public void ConfigurationPaths_NullEnvironment_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new ConfigurationPaths(null!));
    }

    [TestMethod]
    public void ProfileFile_XdgConfigHomeSet_UsesIt()
    {
        _environment.Read("XDG_CONFIG_HOME").Returns("/xdg/config");
        _environment.Read("HOME").Returns("/home/dev");

        Assert.AreEqual("/xdg/config/d365tools/profiles.json", new ConfigurationPaths(_environment).ProfileFile());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("relative/config")]
    public void ProfileFile_NoAbsoluteXdg_FallsBackToHome(string? xdg)
    {
        _environment.Read("XDG_CONFIG_HOME").Returns(xdg);
        _environment.Read("HOME").Returns("/home/dev");

        Assert.AreEqual("/home/dev/.config/d365tools/profiles.json", new ConfigurationPaths(_environment).ProfileFile());
    }

    [TestMethod]
    public void CacheDirectory_UsesXdgCacheHomeOrHome()
    {
        _environment.Read("HOME").Returns("/home/dev");
        Assert.AreEqual("/home/dev/.cache/d365tools", new ConfigurationPaths(_environment).CacheDirectory());

        _environment.Read("XDG_CACHE_HOME").Returns("/xdg/cache");
        Assert.AreEqual("/xdg/cache/d365tools", new ConfigurationPaths(_environment).CacheDirectory());
    }

    [TestMethod]
    public void ProfileFile_NoHome_ThrowsHomeDirectoryUnknown()
    {
        var exception = Assert.ThrowsExactly<D365Exception>(() => new ConfigurationPaths(_environment).ProfileFile());

        Assert.AreEqual(ConnectionErrorKeys.HomeDirectoryUnknown, exception.Error.Key);
        Assert.AreEqual("HOME", exception.Error.Arguments.Single().Value);
    }

    [TestMethod]
    public void ProcessEnvironmentVariables_ReadsProcessEnvironment()
    {
        var name = "D365TOOLS_TEST_" + Guid.NewGuid().ToString("N");
        var variables = new ProcessEnvironmentVariables();
        try
        {
            Assert.IsNull(variables.Read(name));
            Environment.SetEnvironmentVariable(name, "value");
            Assert.AreEqual("value", variables.Read(name));
        }
        finally
        {
            Environment.SetEnvironmentVariable(name, null);
        }
    }

    [TestMethod]
    [DataRow("", null)]
    [DataRow(null, null)]
    [DataRow("v", "v")]
    public void ProcessEnvironmentVariables_EmptyValue_IsNotSet(string? raw, string? expected)
    {
        Assert.AreEqual(expected, new ProcessEnvironmentVariables(name => name == "X" ? raw : "other").Read("X"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ProcessEnvironmentVariables(null!));
    }

    [TestMethod]
    public async Task ProcessRunner_CapturesExitCodeAndStandardOutput()
    {
        var result = await new ProcessRunner().RunAsync("sh", ["-c", "printf out; printf err >&2; exec >&- 2>&-; sleep 0.3; exit 3"], TestContext.CancellationToken);

        Assert.AreEqual(3, result.ExitCode);
        Assert.AreEqual("out", result.StandardOutput);
    }

    [TestMethod]
    public async Task ProcessRunner_MissingProgram_ReturnsNotStarted()
    {
        var result = await new ProcessRunner().RunAsync("d365tools-no-such-program", [], TestContext.CancellationToken);

        Assert.AreEqual(new ProcessResult(ProcessResult.NotStarted, string.Empty), result);
    }

    [TestMethod]
    public void ProcessResult_ToString_HidesOutput()
    {
        Assert.AreEqual("ProcessResult(ExitCode=0)", new ProcessResult(0, "secret").ToString());
    }
}

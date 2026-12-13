// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using D365Tools.Browser.Hosting;
using D365Tools.Browser.Tests.TestSupport;
using D365Tools.Runtime.Errors;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace D365Tools.Browser.Tests.Hosting;

[TestClass]
public sealed class DriverAndMemoryTests
{
    private readonly Dictionary<string, string> _set = [];
    private readonly List<string[]> _calls = [];

    [TestMethod]
    public void Constants_NameTheVariablesAndTheCommand()
    {
        Assert.AreEqual("DVT_BROWSER_NODE", DriverSetup.NodeVariable);
        Assert.AreEqual("PLAYWRIGHT_NODEJS_PATH", DriverSetup.PlaywrightNodeVariable);
        Assert.AreEqual("d365tools-mcp browser install", DriverSetup.InstallCommand);
    }

    [TestMethod]
    public void Configure_PrefersTheOwnVariable()
    {
        Setup(["/own/node", "/playwright/node", "/bin/node"], ("DVT_BROWSER_NODE", "/own/node"), ("PLAYWRIGHT_NODEJS_PATH", "/playwright/node"), ("PATH", "/bin")).Configure();

        Assert.AreEqual("/own/node", _set["PLAYWRIGHT_NODEJS_PATH"]);
    }

    [TestMethod]
    public void Configure_KeepsPlaywrightsVariable()
    {
        Setup(["/playwright/node", "/bin/node"], ("PLAYWRIGHT_NODEJS_PATH", "/playwright/node"), ("PATH", "/bin")).Configure();

        Assert.AreEqual("/playwright/node", _set["PLAYWRIGHT_NODEJS_PATH"]);
    }

    [TestMethod]
    public void Configure_SearchesThePath()
    {
        var path = string.Join(Path.PathSeparator, " ", "/a", " /b ", "/c");
        Setup([Path.Combine("/b", "node.exe"), Path.Combine("/c", "node")], ("PATH", path)).Configure();

        Assert.AreEqual(Path.Combine("/b", "node.exe"), _set["PLAYWRIGHT_NODEJS_PATH"]);
    }

    [TestMethod]
    public void Configure_PrefersNodeBeforeNodeExe()
    {
        Setup([Path.Combine("/a", "node"), Path.Combine("/a", "node.exe")], ("PATH", "/a")).Configure();

        Assert.AreEqual(Path.Combine("/a", "node"), _set["PLAYWRIGHT_NODEJS_PATH"]);
    }

    [TestMethod]
    public void Configure_WithoutNode_Fails()
    {
        foreach (var setup in new[] { Setup([]), Setup([], ("PATH", "/a")), Setup([], ("DVT_BROWSER_NODE", "/missing")) })
        {
            var error = Assert.ThrowsExactly<D365Exception>(setup.Configure);

            Assert.AreEqual(BrowserErrorKeys.NodeMissing, error.Error.Key);
            Assert.AreEqual("DVT_BROWSER_NODE", error.Arg("variable"));
        }

        Assert.AreEqual(0, _set.Count);
    }

    [TestMethod]
    public void InstallFirefox_ConfiguresAndRunsTheDriver()
    {
        Setup(["/n"], ("DVT_BROWSER_NODE", "/n")).InstallFirefox();

        Assert.AreEqual("/n", _set["PLAYWRIGHT_NODEJS_PATH"]);
        Assert.AreEqual(1, _calls.Count);
        CollectionAssert.AreEqual(new[] { "install", "firefox" }, _calls[0]);
    }

    [TestMethod]
    public void InstallFirefox_Failing_ReportsTheExitCode()
    {
        var error = Assert.ThrowsExactly<D365Exception>(Setup(["/n"], code: 3, ("DVT_BROWSER_NODE", "/n")).InstallFirefox);

        Assert.AreEqual(BrowserErrorKeys.InstallFailed, error.Error.Key);
        Assert.AreEqual(3, error.Arg("code"));
    }

    [TestMethod]
    public void InstallFirefox_WithoutNode_DoesNotRunTheDriver()
    {
        Assert.ThrowsExactly<D365Exception>(Setup([]).InstallFirefox);

        Assert.AreEqual(0, _calls.Count);
    }

    [TestMethod]
    public void Constructor_NullEnvironment_Throws() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => new DriverSetup(null!));

    [TestMethod]
    public void Memory_SumsAllDescendants()
    {
        using var folder = new TempFolder();
        Process(folder, 100, 1, 1000, "dotnet");
        Process(folder, 200, 100, 10, "node");
        Process(folder, 300, 200, 5, "Web Content (x) y");
        Process(folder, 400, 1, 99, "other");
        Directory.CreateDirectory(Path.Combine(folder.Path, "self"));
        Directory.CreateDirectory(Path.Combine(folder.Path, "500"));
        Process(folder, 600, 100, 1000, "not a process folder");
        Directory.Move(Path.Combine(folder.Path, "600"), Path.Combine(folder.Path, "6x"));

        Assert.AreEqual(15 * 4096, new ProcessTreeMemory(folder.Path, 4096).DescendantBytes(100));
        Assert.AreEqual(5 * 2, new ProcessTreeMemory(folder.Path, 2).DescendantBytes(200));
        Assert.AreEqual(0, new ProcessTreeMemory(folder.Path, 2).DescendantBytes(300));
    }

    [TestMethod]
    public void Memory_WithoutProcessTable_IsUnknown()
    {
        Assert.IsNull(new ProcessTreeMemory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()), 4096).DescendantBytes(1));
    }

    [TestMethod]
    public void Memory_OfThisSystem_IsMeasuredOnLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Inconclusive("Only Linux has the process table.");
        }

        Assert.IsNotNull(ProcessTreeMemory.System.DescendantBytes(Environment.ProcessId));
        Assert.AreEqual(0, ProcessTreeMemory.System.DescendantBytes(int.MaxValue));
    }

    [TestMethod]
    public void Limits_Default_AreFiveMinutesAndOneAndAHalfGigabytes()
    {
        Assert.AreEqual(TimeSpan.FromMinutes(5), BrowserLimits.Default.IdleTimeout);
        Assert.AreEqual(1536L * 1024 * 1024, BrowserLimits.Default.MemoryLimit);
    }

    private static void Process(TempFolder folder, int id, int parent, long pages, string command)
    {
        var directory = Directory.CreateDirectory(Path.Combine(folder.Path, id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var fields = new string[50];
        Array.Fill(fields, "0");
        fields[0] = "S";
        fields[1] = parent.ToString(System.Globalization.CultureInfo.InvariantCulture);
        fields[21] = pages.ToString(System.Globalization.CultureInfo.InvariantCulture);
        File.WriteAllText(Path.Combine(directory.FullName, "stat"), id + " (" + command + ") " + string.Join(' ', fields));
    }

    private DriverSetup Setup(string[] files, params (string Name, string Value)[] variables) => Setup(files, 0, variables);

    private DriverSetup Setup(string[] files, int code, params (string Name, string Value)[] variables) =>
        new(
            new Variables(variables),
            (name, value) => _set[name] = value,
            file => Array.IndexOf(files, file) >= 0,
            arguments =>
            {
                _calls.Add(arguments);
                return code;
            });
}

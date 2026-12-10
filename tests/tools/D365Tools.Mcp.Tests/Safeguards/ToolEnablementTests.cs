// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using D365Tools.Connection.Dataverse;
using D365Tools.Connection.Profiles;
using D365Tools.Mcp.Configuration;
using D365Tools.Mcp.Safeguards;
using D365Tools.Mcp.Tests.TestSupport;
using D365Tools.Mcp.Tools;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ModelContextProtocol.Protocol;

namespace D365Tools.Mcp.Tests.Safeguards;

[TestClass]
public sealed class ToolEnablementTests
{
    private static readonly ToolDescriptor ReadTool = new(Toolset.Data, false, new Tool { Name = "read" });
    private static readonly ToolDescriptor WriteTool = new(Toolset.Data, true, new Tool { Name = "write" });
    private static readonly ToolDescriptor DevTool = new(Toolset.Dev, false, new Tool { Name = "dev" });

    private static readonly ConnectionCapabilities ReadOnly = new(EnvironmentType.Dev, false);
    private static readonly ConnectionCapabilities Writable = new(EnvironmentType.Dev, true);

    [TestMethod]
    public void ReadTool_NeedsItsToolset()
    {
        Assert.IsTrue(ToolEnablement.IsEnabled(ReadTool, Fixtures.Settings(), ReadOnly));
        Assert.IsFalse(ToolEnablement.IsEnabled(DevTool, Fixtures.Settings(), ReadOnly));
        Assert.IsTrue(ToolEnablement.IsEnabled(DevTool, Fixtures.Settings() with { Toolsets = new HashSet<Toolset> { Toolset.Dev } }, ReadOnly));
    }

    [TestMethod]
    public void Tool_CanBeOfferedByASecondToolset()
    {
        var shared = new ToolDescriptor(Toolset.Data, false, new Tool { Name = "shared" }, Toolset.Dev);

        Assert.IsTrue(ToolEnablement.IsEnabled(shared, Fixtures.Settings() with { Toolsets = new HashSet<Toolset> { Toolset.Dev } }, ReadOnly));
        Assert.IsTrue(ToolEnablement.IsEnabled(shared, Fixtures.Settings(), ReadOnly));
        Assert.IsFalse(ToolEnablement.IsEnabled(shared, Fixtures.Settings() with { Toolsets = new HashSet<Toolset> { Toolset.Metadata } }, ReadOnly));
        Assert.IsFalse(ToolEnablement.IsEnabled(DevTool, Fixtures.Settings() with { Toolsets = new HashSet<Toolset> { Toolset.Data, Toolset.Metadata } }, ReadOnly));
    }

    [TestMethod]
    public void MayWrite_Production_NeedsTheProductionFlag()
    {
        var allowWrite = Fixtures.Settings() with { AllowWrite = true };
        var production = new ConnectionCapabilities(EnvironmentType.Prod, true);

        Assert.IsFalse(ToolEnablement.MayWrite(allowWrite, production));
        Assert.IsTrue(ToolEnablement.MayWrite(allowWrite with { AllowProductionWrite = true }, production));
        Assert.IsFalse(ToolEnablement.IsEnabled(WriteTool, allowWrite, production));
        Assert.IsTrue(ToolEnablement.IsEnabled(WriteTool, allowWrite with { AllowProductionWrite = true }, production));
        Assert.IsFalse(ToolEnablement.MayWrite(allowWrite with { AllowProductionWrite = true }, new ConnectionCapabilities(EnvironmentType.Prod, false)));
        Assert.IsTrue(ToolEnablement.MayWrite(allowWrite, new ConnectionCapabilities(EnvironmentType.Test, true)));
        Assert.ThrowsExactly<ArgumentNullException>(() => ToolEnablement.MayWrite(null!, production));
        Assert.ThrowsExactly<ArgumentNullException>(() => ToolEnablement.MayWrite(allowWrite, null!));
    }

    [TestMethod]
    public void WriteTool_IsNotRegisteredByDefault()
    {
        Assert.IsFalse(ToolEnablement.IsEnabled(WriteTool, Fixtures.Settings(), Writable));
    }

    [TestMethod]
    public void WriteTool_NeedsAllowWriteAndAWritableSession()
    {
        var allowWrite = Fixtures.Settings() with { AllowWrite = true };

        Assert.IsTrue(ToolEnablement.IsEnabled(WriteTool, allowWrite, Writable));
        Assert.IsFalse(ToolEnablement.IsEnabled(WriteTool, allowWrite, ReadOnly));
        Assert.IsFalse(ToolEnablement.IsEnabled(WriteTool, allowWrite with { Toolsets = new HashSet<Toolset> { Toolset.Dev } }, Writable));
    }

    [TestMethod]
    public void Production_WriteNeedsTheExplicitFlag_ThroughTheConnectionGuard()
    {
        var profile = new ConnectionProfile
        {
            Name = "prod",
            EnvironmentUrl = new Uri("https://example.invalid/"),
            EnvironmentType = EnvironmentType.Prod,
            Authentication = new AuthenticationSettings { Kind = AuthenticationKind.DeviceCode, ClientId = "client" },
        };

        Assert.ThrowsExactly<D365Tools.Runtime.Errors.D365Exception>(() => ConnectionCapabilities.Resolve(profile, new ConnectionRequest(Write: true)));
        var granted = ConnectionCapabilities.Resolve(profile, new ConnectionRequest(Write: true, AllowProductionWrite: true));
        Assert.IsTrue(ToolEnablement.IsEnabled(WriteTool, Fixtures.Settings() with { AllowWrite = true, AllowProductionWrite = true }, granted));
    }

    [TestMethod]
    public void Select_KeysByName()
    {
        var selected = ToolEnablement.Select([new StubTool(ReadTool), new StubTool(WriteTool), new StubTool(DevTool)], Fixtures.Settings(), Writable);

        CollectionAssert.AreEquivalent(new[] { "read" }, new List<string>(selected.Keys));
    }

    [TestMethod]
    public void NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ToolEnablement.IsEnabled(null!, Fixtures.Settings(), ReadOnly));
        Assert.ThrowsExactly<ArgumentNullException>(() => ToolEnablement.IsEnabled(ReadTool, null!, ReadOnly));
        Assert.ThrowsExactly<ArgumentNullException>(() => ToolEnablement.IsEnabled(ReadTool, Fixtures.Settings(), null!));
    }

    [TestMethod]
    public void Descriptor_MissingDefinition_Throws()
    {
        var exception = Assert.ThrowsExactly<InvalidOperationException>(() => ToolDescriptor.Load("missing", Toolset.Data, false));

        Assert.AreEqual("D365Tools.Mcp.Tools.Definitions.missing.json", exception.Message);
    }

    [TestMethod]
    public void Descriptor_WriteTool_GetsWriteAnnotations()
    {
        var annotations = ToolDescriptor.Load("retrieve", Toolset.Data, isWrite: true).Definition.Annotations!;

        Assert.IsFalse(annotations.ReadOnlyHint);
        Assert.IsTrue(annotations.DestructiveHint);
        Assert.IsFalse(annotations.IdempotentHint);
    }

    private sealed class StubTool(ToolDescriptor descriptor) : IMcpTool
    {
        public ToolDescriptor Descriptor { get; } = descriptor;

        public Task<ToolResult> ExecuteAsync(ToolArguments arguments, ToolContext context, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}

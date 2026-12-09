// SPDX-License-Identifier: AGPL-3.0-only

using System;
using System.Collections.Generic;
using System.ServiceModel;
using D365Tools.Mcp.Errors;
using D365Tools.Runtime.Errors;
using Microsoft.PowerPlatform.Dataverse.Client.Utils;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;

namespace D365Tools.Mcp.Tests.Errors;

[TestClass]
public sealed class ErrorMapperTests
{
    private static FaultException<OrganizationServiceFault> Fault(uint code, TimeSpan? retryAfter = null)
    {
        var fault = new OrganizationServiceFault { ErrorCode = unchecked((int)code) };
        if (retryAfter is { } value)
        {
            fault.ErrorDetails["Retry-After"] = value;
        }

        return new FaultException<OrganizationServiceFault>(fault, new FaultReason("fault"));
    }

    private static object? Argument(D365Error error, string name) =>
        error.Arguments.TryGetValue(name, out var value) ? value : null;

    [TestMethod]
    [DataRow(0x80072322u)]
    [DataRow(0x80072321u)]
    [DataRow(0x80072326u)]
    public void Map_Throttling_CarriesRetryAfterSeconds(uint code)
    {
        var error = ErrorMapper.Map(Fault(code, TimeSpan.FromSeconds(4.2)));

        Assert.AreEqual("mcp.dataverse.throttled", error.ErrorCode);
        Assert.AreEqual(5, Argument(error, "seconds"));
    }

    [TestMethod]
    public void Map_ThrottlingWithoutHint_UsesDefault()
    {
        Assert.AreEqual(30, Argument(ErrorMapper.Map(Fault(0x80072322u)), "seconds"));
        Assert.AreEqual(1, Argument(ErrorMapper.MapCode(unchecked((int)0x80072322u), TimeSpan.Zero), "seconds"));
    }

    [TestMethod]
    public void Map_RetryAfterOfWrongType_UsesDefault()
    {
        var fault = new OrganizationServiceFault { ErrorCode = unchecked((int)0x80072322u) };
        fault.ErrorDetails["Retry-After"] = "5";

        Assert.AreEqual(30, Argument(ErrorMapper.Map(new FaultException<OrganizationServiceFault>(fault)), "seconds"));
    }

    [TestMethod]
    [DataRow(0x80040217u, "mcp.dataverse.notFound")]
    [DataRow(0x80040220u, "mcp.dataverse.accessDenied")]
    [DataRow(0x80040203u, "mcp.dataverse.invalidRequest")]
    [DataRow(0x80041102u, "mcp.dataverse.invalidRequest")]
    [DataRow(0x80041103u, "mcp.dataverse.invalidRequest")]
    public void Map_KnownFaults(uint code, string expected)
    {
        Assert.AreEqual(expected, ErrorMapper.Map(Fault(code)).ErrorCode);
    }

    [TestMethod]
    public void Map_UnknownFault_CarriesHexCode()
    {
        var error = ErrorMapper.Map(Fault(0x8004AAAAu));

        Assert.AreEqual("mcp.dataverse.failed", error.ErrorCode);
        Assert.AreEqual("0x8004AAAA", Argument(error, "code"));
    }

    [TestMethod]
    public void Map_FaultWithoutDetail_IsUnexpected()
    {
        Assert.AreEqual("mcp.server.unexpected", ErrorMapper.Map(new FaultException<OrganizationServiceFault>(null!)).ErrorCode);
    }

    [TestMethod]
    public void Map_DataverseOperationException_UsesItsCode()
    {
        var exception = new DataverseOperationException("throttled", unchecked((int)0x80072326u), string.Empty, new Dictionary<string, string>(), null);

        Assert.AreEqual("mcp.dataverse.throttled", ErrorMapper.Map(exception).ErrorCode);
    }

    [TestMethod]
    public void Map_OwnError_IsKept()
    {
        var own = new D365Exception(McpErrorKeys.TableDenied, new Runtime.I18n.TranslationArgument("table", "email"));

        Assert.AreSame(own.Error, ErrorMapper.Map(own));
    }

    [TestMethod]
    public void Map_WrappedFault_IsFound()
    {
        Assert.AreEqual("mcp.dataverse.notFound", ErrorMapper.Map(new AggregateException(new InvalidOperationException("outer", Fault(0x80040217u)))).ErrorCode);
    }

    [TestMethod]
    public void Map_Other_IsUnexpected()
    {
        Assert.AreEqual("mcp.server.unexpected", ErrorMapper.Map(new InvalidOperationException("boom")).ErrorCode);
        Assert.ThrowsExactly<ArgumentNullException>(() => ErrorMapper.Map(null!));
    }
}
